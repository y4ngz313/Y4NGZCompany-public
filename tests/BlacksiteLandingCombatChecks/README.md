# Blacksite physical landing and native combat checks

Last updated: 2026-10-04 (#1305 G3: the mineshaft car carries the squad; its lane is only the command lease; the Elevator rows run against it)

Run from the repository root with a Unity 2022.3 editor and local ship sidecar:

```powershell
./tests/BlacksiteLandingCombatChecks/Run.ps1
./tests/BlacksiteLandingCombatChecks/RunNative.ps1
```

Both accept `-UnityEditor` and `-ProjectDirectory`. `Run.ps1` also accepts `-BundlePath`
and `-ContractsBundlePath` (defaulting to `runtime-assets/blacksite-ship.bundle` and
`runtime-assets/lgucontracts.bundle`); the cargo layout scenarios need the contracts bundle
because they measure the real crate. Native checks also accept
`-GameManagedDirectory` and `-BepInExCoreDirectory`. The core directory defaults to
`$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/core`;
override it for another profile. Before staging or launching Unity, the runner requires
`BepInEx.dll`, `0Harmony.dll`, `Mono.Cecil.dll`, `MonoMod.RuntimeDetour.dll` and
`MonoMod.Utils.dll` there, reporting the resolved directory and all missing files (#1788).
`run-regressions.ps1` registers `Run.ps1`
only, as the external `BlacksiteLandingCombatChecks` suite: it is skipped by `all -BeforeLanding`
and executed by `-Suite BlacksiteLandingCombatChecks -IncludeExternal`. `RunNative.ps1` is
invoked explicitly or through `.claude/skills/blacksite-native-sweep/native-sweep.ps1`;
it is not registered by `run-regressions.ps1` (#1101). `RunNative.ps1`
loads the current Company Release DLL from `src/Y4NGZCompany/bin/Release`, so produce it
first with `release/stage-all.ps1 -Package Contracted -NoZip` - the isolated Release
validation path - and never with a bare `dotnet build -c Release`, which replaces the shared
Gale playtest profile. It also loads installed game/Harmony dependencies. Its
`-ContractsBundlePath`/`-EquipmentBundlePath` pair has no defaults and is all-or-nothing:
without both, the ladder-presentation and cargo-deck checks have no bundle and the run stops
at `#943 S11 U5: the contracts bundle path is supplied to the cargo deck checks`. Pass
`runtime-assets/lgucontracts.bundle` and the staged
`release/staging/Contracted/blacksite-equipment.bundle`; relative paths are resolved
against the caller's location before they reach Unity, whose working directory is the
generated project (#1101). Nothing is copied
into a game profile. Local game binaries remain in ignored test artifacts.

`-F2WeaponBundlePath` defaults to
`$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/plugins/BetterArmory/y4ngz-upgrades-mx16a4.armorybundle`.
`MovingRifle`, `CloseRifle`, `Motion` and `All` require that file and forward its resolved
path to Unity; override the parameter for another installed bundle (#1788).

For a bounded check, pass `-Check Witness`, `Raid`, `Motion`, `Combat`, `Transport`, `Parity` or
`Backup` (the full list is `RunNative.ps1`'s `ValidateSet`);
the default `All` runs the full ordered chain. `-CompanyAssembly` and `-CoreAssembly`
select explicit candidate DLLs. A focused success is recorded as `PASS focused <name>` in
the fixture project's `results.txt`; it does not claim the other groups ran.
`Transport` exercises physical cart coupling and rendezvous occupancy.
`Masked` covers #1702 S9 native sight, soldier hold/pose and 3 s kill, stun rescue, corpse conversion/cap, reset purge and client refusal through documented offline transport boundaries.
Since #1788 W2-S1 it also runs `DEAD_SOLDIER_QUIET` (`MaskedVsSoldiersChecks.RunDeadSoldierQuiet`): after a real `KillEnemy` with a retained `FixtureDog` contact, it runs 600 real 60 Hz frames on the host and on a late joiner and requires one `reason=Disabled liveContact=False` decision line, the one-time host release, a settled corpse on each peer and no later combat or presentation work. Base is red on 11 invariants; the fix is green. Mutations that fail it: `DisableForDeath` without `ClearTarget`, and a corpse that never settles. Since #1788 W4-S1 it also runs `HELD_STILL` (`MaskedVsSoldiersChecks.RunHeldStill`) on the real soldier prefab and authored controllers at 60 Hz: A a rifleman held for the full 3.0 s and turned, B a baton raider on the host and a client with a mid-hold reaction, C a stun rescue; it requires the locomotion, turn and aim parameters at 0, layer 0 in StandingPatrol, no gesture or hit trigger and the body pinned facing the captor during the hold, no death state at the turn, and the writer back with no run burst after the rescue.
`Motion` exercises lifecycle, ladder presentation, measured rifle poses and (#1219 C1) the navmesh
island row, `RunPathEndIsland`: a goal on an unreachable island reads `Stalled` and not arrived at the
end of its Partial path.
Use the controller-only contracts bundle produced by
`asset-pipeline/patch-blacksite-controller.py` for a controller-only animation change.
Its byte-preservation receipt is not a substitute for native loadback or a rendered preview.
`-RenderDirectory <dir>` (#1271 S6) drops `-nographics` for that run and lets `BlacksitePresentationCapture.Shot`/`ShotAround` (`PresentationCapture.cs`) write built-in-pipeline review PNGs into `<dir>`; point it under the artifacts root (`C:\Lethal Company Modding\artifacts\Y4NGZCompany\...`), never inside the worktree. Without it every capture call is a no-op.
`Prewarm` (#1788 R5, focused only, never in `All`; `PrewarmChecks.cs`) keeps a graphics device because `ShaderVariantCollection.WarmUp*` does nothing without a GPU. It loads the real ship prefab and the real hosted rifle clips (`-HostedClipBundlePath`, default the Pilot profile's `y4ngz-upgrades-mx16a4.armorybundle`, AudioClips `S_MX16A4_Fire_*`; `gunshot01`/`gunshot02` from the contracts bundle when it is absent, and the log says which) and steps real frames. A BASE DLL run only reports (`[PrewarmTiming] mode=base ...`) and writes `-PrewarmEvidence` (default `<project>/prewarm-evidence.txt`: variant/material counts and each normalised clip's samples, channels, frequency, SHA-256). A candidate run (`BlacksiteRuntimePrewarm.AdvanceShipMaterialsForSpawn` present) drives `PrepareHostedShotsStep` then `Advance(true)` per frame, spawns the real hull on frame 10 through the `DoorApplyChecks` Hull and ticks it, and asserts: one owner per frame (no frame, the spawned ship's claim frame included, holds both an audio and a prewarm unit), no frame over 8 ms, the staged variant count equal to the one computed with the base rule and to the base evidence, clip equivalence with the base evidence (or the synchronous fallback when there is none), no hull renderer rendering before `ShipMaterialsReady`, and both preparations done within 600 frames. Run the base DLL first, then the candidate, with the same `-PrewarmEvidence`; the candidate writes `<name>-candidate.txt` beside it.

`NativeChecks.Run` aborts the whole native run on the first exception any check throws: the
fixtures are one ordered chain (`NativeChecks` -> `HandoffChecks` -> ... ->
`NavigatorChecks` -> `BehaviourChecks` -> `DutyChecks` -> `ApproachChecks`, then
`VanillaRosterChecks`, `ThreatTableChecks` and the rest, with `MeleeConnectChecks` last),
and everything after the throw is simply not executed and
reports nothing. That ordering is deliberate - later fixtures share the scene earlier ones
build - so a single stale expectation silences every check listed after it. Read the run's
final `PASS` line, not the count of `PASS` lines, and treat a missing
`PASS installed native roster` as "not run" rather than "not applicable".

The geometry fixture runs production helpers against real Unity colliders and the
actual ship bundle: a four-degree roll accepted and an eight-degree roll rejected by the
gear-foot spread, a ridge between the gear feet caught by the belly box, misleading floor
names, a real TerrainCollider, a gear foot over a gap, a crate on the drop landing, a wall
across the fall column, a blocked port ladder foot falling back to starboard and both feet
blocked rejecting the site, physical walls absent from baked navigation, unsupported
navigation bridges and bounded failures. It first prints and asserts
the bundle's thruster pod, short ladder and catwalk plate renderer bounds against the policy
constants and reports whether either ladder foot sits under the plate. On flat ground and on each
slope it then asserts that the actual ship's baked deck carries its two one-way links, printing
`PASS actual ship deck links: drop down, ladder up` per slope. The six-member exit and return
(one crossing at a time, fixed durations, a FIFO that never idles, all six down within 20 s) is
proven by the `ShipCrossingChecks` rows in the `Transport` group (`RunHoverExit`,
`RunGroundExitAndReturn`); the crate order by the `CargoLanding` crate-order rows; the stunned
elevator ride by the `Elevator` mid-shaft row.
Cargo layout scenarios (`CargoLayoutChecks.cs`) reproduce the reviewed March/Payload touchdown:
the real ship bundle at yaw 298.9 with the recorded 5.1-degree roll on synthetic sloped ground
(the March scene is not among the extracted moons), and the real `BlacksiteCargoCrate` prefab
loaded from `lgucontracts.bundle`. The crate footprint is measured from that prefab's own solid
colliders and pinned at 1.200 x 0.566 x 0.788 m centred 0.283 m up, so no scenario depends on a
guessed box. With that footprint the layout must choose a site that clears the lip-drop landing,
the passage corridor, the six-slot egress fan, both ladder feet and their staging, the cart
staging, the outgoing entrance route, the entrance door disc and the carved hull footprint, and
must keep the loading approach usable. The site is proven when it is chosen (#874 Q5): the real
crate is then spawned there. Further scenarios
cover a narrow valid alternative (clutter leaving one acceptable bearing), a wholly blocked layout
that every attempt band refuses so the deployment defers, a doorstep rope foot that the cargo rule
refuses before the crate is lowered, and hover deployment where the cable drop point is validated
through the same layout and stands clear of the rappel column.
#1305 H4 (R24) deleted `G4_D16_LOADING_POINT_CART_ROUTE`: the ground cart now goes to the ship's
magnet dock approach, which the deploy proves once (`cartRoute=proven|<refusal>` on the deploy
line), so crate sites are no longer ranked by the cart's route to their loading point.

The hull blocker specs are checked against the actual bundle: every front railing remnant
(`BoardingRailSide`) is covered by a carving box, no box intersects the aisle corridor, every
fixed box lies below the deck plate and around the moon ground at the drop landing, and the
selected starboard ladder mount sits outboard of the carve.

The native fixture retains the installed ShotgunItem enemy spherecast, duplicate-enemy
filter, distance-based force and occlusion logic. Only its player/audio/owner setup is
omitted, and the IHittable receiver substitutes network dispatch with an HP counter.
The actual production observer is installed on that method. Two colliders must produce
one 3-force hit (4 HP to 1 HP); a wall must block the next hit.

For the built lease fixture (#1293 R5: the Nutcracker's registry adapter folded into
`BlacksiteVanillaMonsters`), soldier enumeration, actor setup, the lease's host gate and the gun's
two native RPCs (`AimGunServerRpc`, `FireGunClientRpc`) are test boundaries. The isolated DLL copy
replaces enumeration/Awake and unused constructor navigation allocation so the older
editor does not load the unrelated spawner's newer async-instantiation API. Dead-target
notification (`NotifySoldierUnavailable`), candidate eligibility, the handoff and the gun motor execute
production code. Native state 2, aim/reload flags and the moved gun clocks (`Guns`) must survive the
handoff; then the leased Nutcracker aims once its muzzle bears, waits out its 3.1 s aim clock, fires
once on its shot clock and spends a shell, and reloads on its reload clock (PASS lines
`built production lease: death handoff ...` and `... aims, fires and reloads on its moved clocks`).
The native position-sync check also verifies that small physical walking steps accumulate
into position broadcasts instead of resetting the last-sent baseline.
The built combat-controller fixture checks that losing a target does not issue a hold during
a committed reload/reposition move, that memory and movement expire back to the mission,
that a brief peek without a move deliberately holds position, and that reacquiring the same
identity retains acquisition without updating the observed location. Outbound hold commands,
sight input and replicated weapon storage are the fixture boundaries; the controller's
contact-loss, target-selection and acquisition methods execute from the compiled DLL.
These checks do not simulate native player combat, packet ordering, the full aim rig or a full raid.

## Optional extracted moon fixtures

Pass `-MoonAssetRoot` pointing to the extracted game's asset root containing `Scenes/`,
with Python and PyYAML available. The preparation script copies collision geometry,
original baked navigation and authored links for Offense, March, Vow, Adamance, Rend,
Experimentation and Assurance into the ignored fixture project; gameplay scripts and renderers
are stripped. Named transform markers retain the authored player-ladder endpoints and climb
columns without copying their gameplay scripts. No game assets are tracked.
The physical suite searches Offense and March geometry and requires at least one accepted site per moon
where the shipped vessel supports six physical departures and returns. These are static
extracted scenes: crew-ship separation, seeded hazards/props, live AI, and multiplayer
replication still require the in-game check. Extracted asset versions may differ from
the installed game. See `moon-results.txt` for candidates and rejection summaries.

The landing judge and touchdown loops check Assurance, Experimentation, Vow, Adamance, Rend, Titan
and Landslide when their fixtures are present (Titan and Landslide: the shared moon fixture, see
"Landing judge (#1305)"). Every included moon must seal a plan and touch it down; failures are
collected and fail the run after all moons have reported. Missing fixtures are skipped.

`WorldLadderChecks.cs` also walks the actual Assurance main-entrance ladder in both directions
at 30/60/120 FPS. It checks swept body clearance, bounded movement, stun pauses, ordinary walking
refusing the platform wall, and a newly blocked climb retracing its path to the entry floor.
It also checks the read-only ladder-queue views the `[UAT][WorldLadder]` `waiting` field reports
(idle, one admitted head, a waiting follower, release), including that reading them does not change
who is admitted. That part of the file needs the extracted moon scenes.

`PASS world-ladder column (#874 S5.1)` covers `BlacksiteWorldLadderColumn` on geometry the check
builds itself, so it runs whether or not the moon scenes are extracted: the 2026-09-09 Offense
ladder as an 8.51 m rise with a 1.2 m authored lateral leg at each end. Four members climb it at
30/60/120 FPS, ascending and descending, admitted through the real `BlacksitePassageQueue` and
`BlacksiteWorldLadderColumn` and driven by real `BlacksiteWorldLadderMotor` instances against the
real physical sweeps. It asserts that no two occupants come inside the 1.96 m body column on any
frame, that the column never carries more bodies than clear spans, that all four complete, that
successive mounts are at most 3.00 s apart and that the squad clears the column within 18.00 s.
The same four members admitted the way the 2026-09-09 build admitted them (`Request` without
`Advance`) are measured alongside for contrast and logged, never asserted as correct: they mount
7.70 s apart for a 30.77 s squad total against the column's 2.67 s and 15.07 s.
The file also checks that two ascents and a descent never share the column, that a single blocked
climb still retraces its path to its entry floor, that a blocked upper climber holds while a body
is below it and the lowest is the first to back down, that a refused climber is told why for the
whole 20 s budget and admitted as soon as a span frees, and that the solid soldier body capsule is
on a layer outside the mask the ladder sweeps, so a climber is never refused by the peer above it.
The compiled navigator check verifies that a world climb is a `Crossing` of the body.

## Live verification

Use the ZIP's exact DLL hash in Test 3 and confirm the startup marker
`landing-gear-v1`. Replay Dine/Payload seed **5936059** and Vow/Payload seed **33946087**
(mineshaft elevator; its crew ship datum has never been taken, so the logged value is itself a
result), then Offense/Shadow Raid seed **58817046** and March/Payload seed **43370958**, with
host and one client. There is no access plate: confirm `Crew ship datum:` (with `deck=`),
`Landing gear target: footToDeck=`, `Landing accepted origin= yaw= feet=[...] spread= deck=
drop= ladder=`, `[UAT][ShipAccess] touchdown plan=sealed mode=ground drop=...m ladder=...
exit=... lipNavGap=... liveLeg=complete`, `moon access links=2 (drop=1, ladders=1)`, that the gear stands on the
terrain with the deck as high as the crew ship's, that the squad drops off the lip one at a time
(six `[UAT][ShipPassage] ... begin=exit, kind=LipDrop, duration=0.50` lines and six
`completed=exit`, zero `crossing=aborted`) and climbs the ladder back (six `begin=board,
kind=LadderUp` and six `completed=board`), that no member stands on the deck longer than the
crossings ahead of it, that players
can jump onto the catwalk, and that the `Landing search begins`/`Landing placement evaluated`
lines explain any rejection by gate, near-miss site and gear-foot detail. Time door-open to
sixth exit. On Vow, expect `[Elevator]` lines for boarding, the ride
command, and a five-second session status; four raiders should share one physical ride. Record accepted landing or
explicit no-safe-site rejection, terrain clearance, all six doorway exits, four raiders
reaching the main entrance, two exterior guards, and physical return/contested cargo.
Spawn a Nutcracker and Thumper separately on valid navigation in their normal interior;
record shot IDs, HP deltas, sightlines, current-target death, next-target engagement and
survivor withdrawal. Debug spawns on invalid outdoor navigation cannot establish normal
native enemy behavior. Repeat a following moon to check cleanup and scheduling.


## Navigator integration (#874)

RunNative.ps1 enters play mode to exercise the built navigator with a live NavMeshAgent
on an isolated baked floor. Runtime checks cover destinations, dwells, cabin displacement,
in-place rebinding, rejection of a mid-shaft rebind, and the manual ride carried and restored as a
`Crossing` (#874 S4). The navigator judges no progress: the motion monitor's warp/stalled rules
are BlacksiteMotionStallRegression's, and nothing here pins a stall clock.

`PASS built arrival contract` (#874 S4.2) reads the three arrival values off the live navigator
with each owner applied in turn and asserts stop distance <= arrival floor <= arrival tolerance
across the movement default, the nominal 0.45/0.65/0.80/1.80 m order tolerances the board hands
out with no reach contract behind them, the landing corridor, an order approach profile, a combat
profile applied over a live order profile at the `BlacksiteApproachProfile` floors, a
world-interaction override stacked over both, and the baseline every owner releases to. It also
asserts that the stop distance in the contract is the one the agent actually has, that the minimum
destination change is the navigator's own 1 m re-issue hysteresis plus one 0.45 m agent radius,
and that a reach-gated order no longer inherits the 1.8 m duty tolerance.

`PASS built plain-destination supervision` (#874 S4.2) clears the interaction coordinator's
desired destination, issues a plain agent destination and drives real maintenance, which keeps the
agent on the mesh and ends an expired dwell.

The fixture removes RuntimeInitializeOnLoadMethod attributes only from its local copies of
installed libraries: their newer-player startup (especially Burst direct-call registration)
cannot run in this editor. Network dispatch and native actor teardown are
fixture boundaries. The built navigator and its agent calls are not replaced.
The existing native combat checks still run in the same fixture.

Gameplay comparison still requires a Vow host/client run: observe all six soldiers leave,
follow their duty routes, respond to contact, survive lost sight, and return via the ladder.
Compare against the combat-continuity candidate for new pauses, wrong-floor snaps or movement
disagreement between peers.


## Behaviour selector integration (#874)

BlacksiteBehaviourRegression exhausts candidate combinations and checks interruptions, protected
carrier priority, same-score continuity and bounded fallback. RunNative.ps1 also exercises the
compiled soldier dispatch through BehaviourChecks.cs. That fixture supplies controlled combat/
hazard availability and manifest orders, then verifies immediate fallback to a real hold goal,
combat preemption without planner queries, search/objective/carrier dispatch, and committed-frame
selection cadence. The existing compiled combat and navigator checks cover their actual actions.

For Vow acceptance, include a period with no available work and repeated brief contact loss.
Watch [UAT][Behaviour] and [UAT][Member] for repeated changes; report order-kind changes more than
once per two seconds, new idle freezing, or a traversal interrupted by combat. The selector does
not own job planning; the manifest duty board below supplies those goals. Since #1293 R1
BehaviourChecks' exact-awareness rows read a `Saw` Monster row the member's own sight bit holds, in
a fixture-owned table (`TryGetWorld` patched, `PerceptionSlot` saved and restored).


## Duty board integration (#874)

RunNative.ps1 also runs DutyChecks.cs against the compiled manifest on the navigator fixture's
baked floor. It checks outdoor/indoor node selection, incomplete outdoor path rejection, retained
goals and assignment time, world transitions,
combat/traversal deferral, guard transitions and cleanup. The director's removed competing
order/sweep methods must remain absent. The job clock is offset by 100 seconds to simulate spent
budgets without negative sentinel timestamps or real-time waiting; that offset is removed before
the backup/idle checks below, which move real actors and write progress timestamps instead. Actor availability, server
director lookup, outbound recovery and unspawned network teardown are fixture boundaries;
manifest planning, path calculations, cached jobs and progress decisions execute production code.

`PASS built duty churn, persistence and reach arrival` (#874 S4.2) covers three things in the same
fixture. Destination churn: an arrived discretionary duty offered a post one metre from the one it
holds keeps the post it holds, still spends its ordinary two-second dwell, and takes a post four
metres away normally - so a guard post cannot be re-issued more than once a second and a goal the
navigator would silently drop is never handed out. Persistence: boarding retires the duty, a
retired member has no order (#1305 S: `TryGetOrder` is false, never a hold at its feet) and no duty
entry or reset budget however often it asks, a member the board owns again gets a duty on first sight, and a duty-issued
order reports the `duty:<kind>` issuer tag its destinations are logged with. Reach arrival: an
order with a 0.60 m reach owns the agent's stopping distance, its worst-case settle lands inside
that reach, its three arrival values are ordered and all inside the gate, and the settle the 1.1 m
movement default would produce is outside both the order's floor and its tolerance - so a member
parked there is not declared arrived by a 1.45 m floor and a 1.8 m board tolerance. The headless
per-frame route-query budget is released by hand, because the editor run has no frames for it to
refill on. The planner answers the monitor through one entry point: the check asserts
`NoteStalled` exists on the planner beside `Tick` and `RequestImmediateReplan` (#874 S4). The
blocked-answer ladder rows (resite, regroup, reroute, fallback, the lone-holder reroute) are gone
with the ladder.

`PASS withdrawal deferral (#874 N4)` runs in the `Raid` group, after the raid retrieval chain and on
its mission. Six unspawned members (four baton raiders, two rifle guards) are registered with the
real squad director, member 3 holds a Reserved Payload inside and the mission clock reads 39 s.
Member 1 dies and its casualty call dispatches both guards through `RequestGuardBackup`; member 2
dies and the backup hold must mask the casualty rule with no `withdrawal` line. Both guards are
released through `EndGuardBackup`, and the next `UpdateRaidState` must not commit: it must log
`withdrawal deferred: ... blockedBy=holder:3, object=7419, reason=objectiveProgress`. The rule must
commit once the holder steps outside, and again, after a reset with the holder back inside, once the
planner's `NoteStalled` (the monitor's `stalled` signal for the holder, #874 S4) releases the
reservation.

`PASS R2 A1e RefusedOutsideLegClosesJob` (#1293 R2) runs next on the same mission. An outdoor slope is
baked away from the raid floor (plates at y 0 and y -3), and a `FixtureTimeOfDay` floods it with the
plane at y -1.5. Member 6 stands outside on the dry plate, with no destination issued yet. He holds a
Reserved outside Payload with its attempt open, and `ReconcileObjectiveClaims` leases him the claim and
the board. `SetDestinationThrottled` (the order executor's walk) to the drowned plate is refused
(floodedGoal). One `BlacksiteMotionMonitor.Tick` must log `stalled ... cause=floodedGoal`, close the
attempt Failed (result Invalidated, `reason=stalled path=`), leave the record with no carrier and
release both leases. Ticks over the next 18 s, with the refusal still standing and no new request,
must not answer him again. What the record becomes is the holder's own reach verdict (#1305 C4),
which the Burrow and mineshaft holder rows pin; this row no longer asserts the phase.

`PASS #1305 C4 BurrowOutsideHolderNoVerdict` (`RunBurrowReach`) runs next on the same mission, at the
coordinates of 2026-10-03 Burrow round 3 (`playtest-2026-10-03-0925/LogOutput.log` 21405-21413,
21625-21642). Two interior islands at y -197.40 are baked with nothing joining them: one under the
inside main entrance (-2.14, -197.40, -1.05), the other under the drive's stand point (49.85, -197.40,
-5.62). The setup proves that members 0 and 1's points (46.22, -3.40) and (50.53, -8.13) route
PathComplete to the stand point and the entrance routes PathPartial, as line 21631 read. ShadowDrive
1048 is Reserved through the manifest's own `BeginAttempt`. Member 2 stands outside at his stall goal
(123.89, -13.22, 100.98). The planner's `NoteStalled` (path Complete) closes the attempt, the drive is
re-reserved, and `NoteStalled` closes it again. The drive must stay Available with no
`withdrawal=noStandingPoint`. Both `[Job]` closes must read `outcome=Interrupted, objectiveFailures=0/6`,
and no `event=lost` is written. On base d2f47b2c the second close withdraws the drive noStandingPoint.
(Its old row (b), `BurrowInsideHolderPartialIsLost` - one close by an inside holder whose route is
PathPartial writes the drive off - asserted the write-off #1305 G1 (D19) deleted, and went with it.)

`PASS #1305 G1 (R19) MineshaftPartialHolderRearms` (`RunMineshaftPartialHolder`) runs after Burrow on the same
mission, at the world coordinates of 2026-10-04 round 3 (`blacksite-pass-5/playtest-2026-10-04-1003/LogOutput.log`
39243-39262, the car from the geometry line 4551), no offset. Baked boxes: the top storey round the
holder (0.84, -161.75, 1006.67) and the car's top landing; the bottom storey round the bottom landing
(y -199.15), a slab ramp up to an apron at the lock's level outside the container door (lock
(62.75, -192.40, 963.20), ring facing +x); and the container's floor behind the shut door holding the
stand (60.59, -192.38, 963.68), 0.7 m of nothing from the apron. The car is `MineshaftOracleChecks.BuildCar`
at ride point (2.99, -161.75, 1003.30) with a 37.40 m shaft, turned to the log's door normal (-x), on a
fixture round manager; both lifecycles are skipped. The setup proves the native landings within 0.5 m
of 4551's, the holder walking to the top landing, the bottom landing walking to the door, and the stand
PathPartial from both storeys (39243's spokes). ShadowDrive 651 is Reserved to member 2 through
`BeginAttempt` before each close, the attempts kept. (a) Two `NoteStalled` (path Partial, 39254's goal)
by the log's holder: after each the drive is Available, the `[Job]` line reads `objectiveFailures=1/6`
then `2/6` and `withdrawal=none`, and no `[Objective] event=lost` line is written; the holder's own
service route is `PartialFrontier`, rides the car and ends under 4 m from the stand. (b) D19: a holder
40 m over the top storey, on no navmesh (`Unsupported`), is Available with `withdrawal=none` and no
`event=lost` after his first close, and Unavailable with `withdrawal=noStandingPoint` at 2/6 and exactly
one `event=lost` after his second. Base ab10ecc5 withdraws and writes off at the first close in both
halves (39255-39259). Mutant: in `B/BlacksiteReachability.cs` `Walk`, `path.status == NavMeshPathStatus.PathInvalid`
made `path.status != NavMeshPathStatus.PathComplete` (every Partial walk Unsupported) fails (a) at close 2:
`... leaves drive 651 Available, withdrawal=none, at failures 2/6 ...; saw Unavailable`.

`PASS #1305 G1 (R19) DivideWriteOffSalvage` (`RunDivideWriteOff`, was `#1305 E2`) runs after it, at the
world coordinates of `playtest-2026-10-03-1702/LogOutput.log` round 2 (Default mode, 13999): apparatus
338 at (-3161.80, -195.06, 19.23) (14002), 2.41 m over its support floor (14137), a box collider with
no navmesh within 0.5 m (16544 `standingPoint=none`), four unspawned baton raiders in the room baked
round them, six scrap items, the director's inside entrance at the log's lead (14145), no contract and
the passage proven. The ring refuses (`no local standing point on target support floor`), so the
holder's own route is `Unsupported`. Close 1 (`NoteStalled`, `Partial`) leaves it `Available` at 1/6,
`withdrawal=none`, no `event=lost`; close 2, the reservation reopened with `BeginAttempt`, withdraws it
`noStandingPoint` at 2/6 with exactly one `event=lost`, registers the four salvage items nearest the
entrance (one per alive raider, `[Raid] fallback mission selected: Salvage, mode=Default, limit=4`,
the apparatus never selected again), and one `AssignReservations` pass reserves them to four distinct
raiders. Until #1305 G1 (D19) it asserted the write-off at close 1; base ab10ecc5 still does that, so
it fails close 1 there (`saw Unavailable`).

`PASS #1305 G5 (D17) HeldPrimaryWorkReplay` (`RunHeldPrimaryWork`) runs after it. Source:
`playtest-2026-10-04-1003/LogOutput.log` round 3 (ShadowRaid, mineshaft, L28244-43383), t=1548-1640: drive 651
was Reserved by member 2 from t=1548.27 (31210) and the board read `ObjectiveBoard:0 holder=2 ... waiting=0,1,3`
at 32630 and still at 34697 (`longestWait=85.82`); 32 scrap items were spawned and no salvage was registered.
The log's points are FLATTENED onto one baked storey at y -199.20 (the car and the lock's level are the
MineshaftPartialHolder row's): the drive's stand (60.59, ·, 963.68) (31210), member 2 at the ring's operator
point (-1.33, ·, 1003.30) (32643), member 0 at his hold (1.17, ·, 1006.66) (32394), members 1 and 3 at the car's
top landing (1.32, ·, 1003.30) where they queued (32269-32271), member 3 a metre behind, the inside entrance
(7.33, ·, 1002.82) (31419); the log names no scrap position, so the two `FixtureCargo` items are the fixture's
own on that storey. The contract is ShadowRaid (HardDrive mode), the passage is proven, the drive is a record
Reserved to member 2 with `BeginAttempt` and `ReconcileObjectiveClaims` (claim and board leased to him), no
ring is resolved (no stand refusal). Steps: (a) `Discover` then `AssignReservations`; (b) two
`[Objective] registered Salvage` lines while 651 is still Reserved; (c) the board lane holds member 2 with no
waiter; (d) exactly two Salvage records Reserved, to members 1 and 3, and member 0 (the first-ranked
record-less raider, the escort) holds none; (e) `ResolveSquadFocus(member 0)` is Carrier on member 2;
(f) member 1's record written Loaded with no carrier and `AssignReservations` again: member 1 holds nothing,
the board still has no waiter, his focus is Search `sweeping while the operator works`, member 0 is still
Carrier; (g) a third scrap item registered through `Add` stays Available, 651 is released into its retry
window through `ReleaseJob` (as the `ShouldTransfer` handover does) and `AssignReservations` runs: neither
member 2 nor member 0 reserves the leftover. Base dca7e32f registers nothing while the drive is held, so it
fails (b): `... saw 0 registered Salvage line(s), drive Reserved`. Mutants: restoring the enqueue branch fails
(c) (`waiting=0,1,3`); deleting the retry-window skip fails (g).

`PASS squad focus (#874 S6.4)` runs from the same duty fixture. A ShadowDrive record is written
into the manifest's replicated list (writing the backing list is a replication boundary; nothing
under test reads it any differently) and the check asserts that an unassigned member in the
record's world, with the record Available and nobody holding it, is issued SupportPoint's own
reserved slot on the record's support ring, judged against the RECORD's storey and not the
member's own height, instead of the frontier node the fixture also offers. The issued point is an
ordinary order destination with no exact approach of its own. Since #874 Q1 `ClaimDestination`
takes the caller's acceptance radius and never moves a point further than that goal's own
completion test allows. An ordinary issued destination therefore no longer accepts a crowd offset
in production: a default goal's tolerance is 0.05 m. The check supplies the claim allowance
explicitly, as the arrival table's widest ring (`BlacksiteArrivalPolicy.MaxClaimOffset`), claims
that same point twice and confirms the second claimant is separated by the crowd offset. Setting
the record `Unavailable` releases the member back to the frontier node, and the
member's anchor kind and object are recorded exactly once per change for the `[UAT][Objective]
event=focus` line. The same block pins `BlacksiteSquadFocusPolicy.Attainable`/`Rank` against every
value of the real `BlacksiteObjectivePhase`, which is what keeps the Behaviour regression's phase
stub honest.

The PASS line is now `PASS squad focus (#874 S6.4), the objective kind vocabulary and the custody
approach contract (#964 S14 U2)`, because the same block also pins the real
`BlacksiteObjectiveKind` by name AND by wire value against the list
`ShadowDrive, Survey, Apparatus, Payload, Loot, Salvage, Witness`, in that order. The enum is
byte-backed wire format declared beside a `NetworkSerializable` struct, so it cannot be compiled
headlessly at all, and this is the only check in the repo that can see the real thing: it is what
keeps `tests/BlacksiteJobLifecycleRegression/ObjectiveKindStub.cs` honest, exactly as the phase pin
above keeps the Behaviour regression's phase stub honest, and a rename, a reorder or a renumber
fails here rather than on the wire. It then reads
`BlacksiteObjectiveManifestController.CustodyReachDistance` and `.CustodyStopDistance` off the real
type and asserts the derivation rather than the literal: the reach equals
`BlacksiteCustodySettings.CustodyTakeDistance`, the stop equals that reach less
`BlacksiteArrivalPolicy.SettleSlack` and `.ProfileReachMargin`, and a settled escort
(stop plus slack) stands strictly inside the reach. Those two constants live in a Unity-bound file,
so `tests/BlacksiteBehaviourRegression` pins the same arithmetic headlessly and this pins it to the
shipped numbers.

`PASS guard ground post (#874 S8.8)` runs from the same duty fixture, with the ship's rendezvous
published 4 m from the fixture hull so the real `BlacksiteHullBlockers.InsideGroundFootprint` rule
at the ship's landing pose refuses the patrol candidates near the hull (run 1's own case). A ship
guard still on the ship at deck height, 14 m above the rendezvous, is planned no post with
`source=notDeployed`; his Guard goal is then his ground slot (#1305 S), never his deck stance, so
the navigator issues a ground point and the duty measures the same point (run 1's permanent `remaining=44.1,
cause=NoProgress` was the deck goal and the clamped issue disagreeing). The same guard on the ground is given either a patrol
loop waypoint (`source=patrol:<i>/<n>`) or, with every candidate refused, the ground rendezvous
projected within one body width (0.90 m, `source=rendezvousProjected`): on the rendezvous storey,
inside the 12 m leash (`BlacksitePatrolPolicy.LeashMetres`, read by `DutyChecks.cs:506`) and never its own position. Since #874 Q6 the 3.5 m ring is gone and the
leash is a route test (pinned by the BlacksiteMotionStallRegression leash rows). The block
also measures RC-F: five retries that each discard the held patrol point exactly as the
duty board does, plan the same post (1 distinct post, 0.00 m spread), so the discard re-runs the
planner rather than hopping waypoints.

For Vow host/client acceptance, leave the squad without available objectives outdoors, then allow
a real interior reservation. Confirm outdoor patrol/search, purposeful entry/support, stable duty
goals through brief contact loss, blocked-duty recovery, guard separation and ladder return.
Review [UAT][Job], [UAT][Behaviour] and [UAT][Member] for unexplained repeated changes faster than
once per two seconds, renewed idle freezing or traversal interruption. Full raid cohesion and
pacing still need gameplay judgment.


## Crowd claim offset (#874 S4.3)

ClaimChecks.cs runs from the duty-board fixture, so `BlacksiteSquadDirector.ClaimDestination`
executes against the same baked floor a real member walks. One actor is moved and turned between
calls to model each claimant, because the method reads only the calling member's transform and
member index; the claimant tokens are the only fixture boundary. It checks that the first claimant
on a free post keeps the requested point; that ten re-issues across a simulated three seconds while
the member turns 180 degrees between issues return the same point (under 0.05 m of movement) on an
unchanged claimant set; that one overlapping claimant is displaced two agent radii (0.90 m) along
its own world approach bearing and two claimants from opposite sides take opposite, world-fixed
sides; that a ten-second guard leg at the 0.45-second decision cadence never crosses the
navigator's one-metre re-issue hysteresis and never alternates sides; that a joining third claimant
is absorbed by exactly one recompute to 1.35 m without flipping the side; that an exact claim still
returns the requested point and is still published; and that a member standing on the contested
point falls back to a member-index bearing that does not follow facing. The 1.1 m shared-destination
window is asserted unchanged. #1293 R3: a claim has no lifetime. It is held across other claimants'
calls, and `ReleaseDestinationClaim` drops only the member's own claim.

`BlacksiteClaimChecks.RunHeldThroughWalk` (#1293 R3) runs in `-Check Backup` on its own floor,
director and disabled soldier, on real frames with a 0.1 s capture step. A walker claims a free
point through `TryClaimDestination` and walks to it for 6 s with no further call. A squadmate then
claims the same point and must be displaced exactly as it is against the walker's fresh claim. It
prints `PASS held destination claim (#1293 R3)`.

Before S4.3 the turning case failed at about 2.4 m of movement per issue, which is the
facing-relative offset the run's alternating guard goals came from.

## Ladder presentation (#874 S5.2)

`LadderPresentationChecks.cs` runs from `HandoffChecks.cs` and needs both `-ContractsBundlePath`
and `-EquipmentBundlePath`. It binds the actual `BlacksiteBatonRuntime` and
`BlacksiteInsurgentRuntime` controllers to the actual contracts soldier prefab and drives the
compiled `UpdateEquipmentPresentation` and `UpdateAnimation` over the
`(traversal kind, UsesBaton)` matrix on host and on a client peer, stepping the animator by hand
and reading layer-0 `shortNameHash`. `BatonRope` (-37504892) and `StandingPatrol` (1608566841)
are pinned as constants, so a state rename fails here.

It asserts that both rope directions play `BatonRope` (#874 S5: the frozen descent pose is gone) and
that no ladder kind, and no climbing pose whose kind has not replicated, ever reaches it. #1283 S3b
D1: the equipment sidecar authors no ladder state, so on the ladder itself (`Mounting`, `Climbing`,
`Dismounting`) a baton member wears the rifle pair (`BlacksiteInsurgentRuntime` and its humanoid
avatar) and plays `LadderMount` and then the rise, taking `LadderDescend` on a descent, with
`_animator.speed` left at 1, on the shipped sidecar and on every authored sidecar variant; these
ladder rows step in production order (`UpdateAnimation`, then `UpdateEquipmentPresentation`)
because `UpdateAnimation` writes the rifle controller's `Climbing` bool. A hit during that
`LadderClimb` keeps `LadderClimb` and the baton selector never runs on the ladder: across the hit
window `_presentedBatonHitSequence` and `_batonAnimation` stay as they were (#1283 S3a A7; the rifle
controller has no `BatonHit`, so the selector's own writes are the evidence). It also asserts that a
rifle controller with no ladder state shows plain `StandingPatrol` on the rungs (#1283 S3b: the
0.333 slow-walk ladder substitute is gone; only a rope with no `BatonRope` keeps that stand-in) and
hands the animator speed back on leaving the ladder; that `ApplyGuardRopeAnimation` and
`AlignRopeHands` never engage for a ladder kind and still do on the cable; and that each member logs
exactly one `event=presentation` line per round naming the capability it found (`fallback=none` or
`fallback=StandingPatrol`). The shipped controllers' capability is printed as `S52_CAPABILITY`.

On the #874 S5.2 baseline every ladder kind reported `-37504892` (`BatonRope`) on host and client and
no presentation line was emitted at all.

`PASS rope clip at the crossing rate (#874 S5)`: `CrossingAnimatorSpeed(2.6, 1.82)` is 1.4286 and
clamps at both ends; with `_crossingPlaybackSpeed` at 1.43, both loadouts on host and client commit
`BatonRope` for rope-descend and rope-ascend, `Animator.speed` is the published rate, and 18 frames
advance the unscaled `BS_RopeClimb` clip by `18 * Dt * 1.43` seconds.

`PASS jump timing (#1271)`: `JUMP_TIMING` samples the bundled `BS_Melee_Unarmed_Jump` on the soldier
skeleton with the equipment pair and prints the clip's takeoff and landing (the lowest foot crossing
its standing level, which with the baked-flat vertical root is the body crossing its standing
height) and the rise curve; `JumpTakeoffNormalizedTime` must be within 0.03 of the takeoff. On both
loadouts, host and client, a 0.3 s crossing plays no jump state and swaps no controller/avatar. A
0.8 s baton crossing enters `BatonJump` on its first frame at the takeoff and ends within 0.03 of
the measured landing. Render frame `jump-0.3s-mid` (rifle, host) with `-RenderDirectory`.
`JUMP_TIMING_RIFLE` (`RunRifleJumpTiming`) measures the rifle controller's own `Jump` state on the
rifle avatar by the same foot rule and prints it beside the baton constants. It then asserts
(#1283 S3a A2) that a 0.8 s rifle crossing, host and client, plays the rifle `Jump` state with no
controller/avatar swap and no `BatonJump`: it enters on the first frame within 0.01 of
`JumpTakeoffNormalizedTime` and ends within 0.03 of the rifle clip's measured landing, with the
traversal latch held and the weapon renderers enabled, and prints `PASS rifle jump (#1283 S3a A2)`.
A rifle controller without a `Jump` state fails the row. It renders `jump-0.8s-mid` and
`jump-rifle-mid-front`/`-side`/`-q34` under `-RenderDirectory`. `RunSharedJumpPlayback` expects the
rifle's `Jump` hash on the rifle's own controller/avatar pair.
`PASS built jump traversal` (`NavigatorChecks.RunJumpChecks`) asserts `JumpAnimatorSpeed` is the
unclamped airtime ratio (4 s gives 0.1675, 0.3 s gives 2.233) and `ShowsJumpClip` holds only at or
above `JumpClipMinimumCrossingSeconds`.

`PASS no fall presentation (#874 S5)`: a lip crossing resolves to `BlacksiteTraversalKind.None`, and 30 rifle frames
with nothing published stay in `StandingPatrol` without reaching `LipDrop`/`LipLand` or raising
`Dropping`. Whether the shipped rifle controller carries those states is printed as `S5_FINDING`,
not failed: #1271 S7 removed them from the promoted bundle, so all three should read `False` there,
and the row still only reports.

`PASS ship ladder alignment (#1271 S6, #1283 S4)` (`RunShipLadderAlignment`, host): the production ship
crossing constructor builds a `LadderUp` climb on a hull pitched 6, yawed 37 and rolled 3 degrees,
with the body 1 m off the mount (a walked lead leg, so the mount begins mid-stride: a scratch twin of
the crossing must reach `Mounting` after more than 0.1 s) and a synthetic deck leg after the top
(0.8 m inboard, then 1.2 m toward the bow, the way the board crossing walks to its seat);
ticked at 60 Hz on the shipped rifle soldier with `FaceCombatPointAtStep` and published by
`UpdatePoseFlagsServer`, the climb is sampled by height, at 25/50/75 % of the rise, where the root
stands within 0.15 m of 0.55 m (the players' `LadderNode`) off the rung plane and faces the rungs
within 10 degrees. The host publishes `Mounting`, `Climbing`, `Dismounting` and then `None` (the deck
leg) in order, the body lands on the deck end within 1 mm, halfway along the deck leg the
`FacingHint` is the leg's planar travel direction within 1 degree, and the body ends it facing that
way within 10 degrees (`S1271_LADDER` prints duration, planned time, `mountAt`, standoff, facing and
phases). Each frame from 0.1 s before to 0.3 s after the mount logs a `#1283 S4 mount-frame fNN`
line (phase, state, normalized time, transition). It fails if the ladder is the two-point chord
again, if a climbed segment faces its own planar lean, if `_ladderPhase` is pinned to `Climbing`, or
if the crossing stops at the top. With `-RenderDirectory` it adds a render-only
ladder (rails, a rung every 0.485 m, the ship `LadderShort` rung pitch) and writes side-eye frames
`ladder-climb-25`/`-50`/`-75` from 4 m out, looking at 2.0 m above the root (the scaled soldier's chest),
plus `s4-mount-fNN` for each mount frame and `s4-topout-90`/`-95`/`-100` (of the ladder part) and
`s4-topout-deck50`/`-deck100` (of the deck leg).

The dismount rows (#1283 S4, `CheckDismountHold`, both loadouts on host and client in the
baton and rifle matrices) now pin the hold rather than `StandingPatrol`: with `Dismounting` published
a `LadderUp` member plays `LadderTopOut` where the controller has it, else stays in the rise state
with `ClimbRate` 0; a `LadderDown` dismount always holds the descend (or, without it, the climb)
state. Only a controller with no ladder state keeps the `StandingPatrol` substitute.

`PASS baton rifle ladder (#1283 S3b D1, ship ladder)` and `(..., world ladder)`
(`RunBatonRifleLadder`, each on a fresh baton soldier): the host drives the production motor - the
ship crossing of `RunShipLadderAlignment`, or a `BlacksiteWorldLadderMotor` on WorldLadderChecks'
8.51 m column up and then down - publishes it with `UpdatePoseFlagsServer` and presents in
production order; a client then replays only the published pose flags, traversal kind and ladder
phase frame for frame. On every frame with the climbing bit, a ladder kind and `Mounting`,
`Climbing` or `Dismounting` the member wears `BlacksiteInsurgentRuntime` with the prefab's humanoid
avatar, the `Aim` and `Carry` layers are at weight 0, a stand-in rifle seated under
`BlacksiteWeaponRoot` before the first bind stays hidden and the baton stays active on its hip
socket; every other frame (the approach, the deck leg, after the crossing) wears the baton pair. It
plays `LadderMount` on every `Mounting` frame and the rise state (`LadderDescend` on the world
descent) on every `Climbing` frame, the first `Dismounting` frame of each crossing passes
`CheckDismountHold`, and after the crossing the baton writer re-issues its own state. On the
`BatonLadder*` code every rung frame is on the baton pair and both rows fail.

Honest limits: an `-executeMethod` run is one synchronous frame, so the animator is stepped by
hand; host and client are the same actor with `IsServerAuthority` patched either way, which proves
the writers read only `_poseFlags`, the replicated traversal kind and ladder phase but not real
replication timing; and the no-jump-state branch is proved on fixture-authored sidecars built from
the bundle's own `BS_RopeClimb`, because the shipped sidecar carries both jump states.

## Combat arbitration (#874 S7.2 and S7.3)

`CombatArbitrationChecks.cs` runs from `HandoffChecks.cs` and emits
`PASS combat arbitration (#874 S7.2)`. It builds its own ground surface, bakes navigation at the
game's authored 0.35 m agent radius, and drives the compiled `BlacksiteSoldierBrain.Tick`, the
`BlacksiteBehaviourSelector` decision rule, `ThreatProximity` and `EngageBaton` on one baton member
against one contact. It pins acceptance rows A, C and I of `findings-reactivity.md` section 4:

- the threat input itself: a contact the member's own eyes hold as a `Saw` row at 8 m is
  `ThreatRadius`, one inside `BatonAttackRange` is `MeleeReach`, one at 20 m is `None`, and a `Told`
  or a `Heard` row is `None` at 8 m, which is the #314 locality model (the row's source) stated as a
  test;
- A: Combat is committed and the close-in goal is issued on the 1.72 m stand-off circle in the SAME
  think, while idle, while holding a cover-style squad order, while withdrawing and while walking to
  an entrance, and not during a committed traversal by a contact that has not hit him. The
  withdrawing case also asserts that `DefensiveOnly` is lifted for the member that fights;
- B is deleted (#1305 H, C2): the score table, its 1.5 s floor, the `[UAT][BehaviourHold]` line and
  the brain's Hazard candidate went together; the decision rule itself keeps a committed Combat
  ahead of a withdrawal;
- C: with every lane on the ring refused (a Harmony prefix on `BlacksitePhysicalStep.CanOccupy`),
  `TryExecuteSelectedCombat` returns true under `reason=combat-holding-lane`, the readiness is
  `HoldingLane` with its blocked text kept, the member holds where it stands with
  `movementOwner=hold`, the next think retries the ring from a rotated bearing, and no squad order is
  executed. A contact with no route at all is still `ApproachBlocked`, which is the case
  `MeleeApproachChecks` pins unchanged;
- I: the cover-assigned member selects Combat rather than its squad order;
- the carrier rule in both directions;
- `ENTRANCE_USE_YIELDS_TO_ATTACKER` (#1305 H): a player who hits the member through the production
  `ApplyDamageServer` from inside the band takes the frame from a committed elevator ride (the first
  accepted Combat interrupts it exactly once, also after an earlier fight and an entrance walk, and
  after a Combat attempt refused for want of a route, which interrupts nothing) and from an entrance
  use (the damage path's own stimulus interrupt ends it); an attacker in band but off the walkable
  ground is refused and never interrupts the ride, hit after hit; a player in band who never hit him,
  or a bystander in band while the attacker stands 20 m away, takes neither. The coordinator's use,
  ride, tick and `Interrupt` are fixture boundaries for that row only;
- `CAPTOR_RESCUE_INTERRUPTS_AFTER_REFUSAL` (#1305 H C1): a rescue (the election is a fixture boundary:
  `TryGetRescueContact` answers true; the captor is the file's contact) whose first attempt is
  refused - the captor in band but off the walkable ground - interrupts neither an entrance use nor
  the job's pre-boarding elevator task; once the captor is reachable the first accepted Combat
  interrupts the task exactly once through the production `Interrupt`, with the task's goal planted
  as the coordinator's desired destination and the agent's destination, and the member's goal and
  agent destination are combat's close-in, not the task's; the fight's own interaction step is not
  interrupted again: (a) entrance use, (b) pre-boarding elevator task. Two rifle variants on the
  pre-boarding elevator task, with `TrySetSmartDestination` answering every request with the task's
  step as `TryHandleDestination` does with a task live: (c, VerifyLive5) a rifleman whose first
  accepted Combat commits a reposition walks the committed `_repositionDestination` after the
  interrupt, not the task's step; (d, VerifyLive6) one whose first accepted Combat commits no move
  (LostSight, no strafe or cover search due) carries no agent path toward the task's point on any of
  18 frames (0.3 s at 60 Hz) of `TickMaintenance` after the interrupt, the hold's 0.18 s deadline
  closed by hand with `EndDwell` on its frame;
- `CARRIER_REACH_NO_FLIPFLOP` (#1305 H C4): a carrier enters Combat at the melee gate, keeps
  `MeleeReach` and Combat while the contact crosses the gate six times inside the stop-distance band
  (`ArrivalTolerance`, 0.35 m),
  hands the decision back to his job beyond `CarrierHoldReach`, and re-enters only at the gate.

The #1305 H rows - `ENTRANCE_USE_YIELDS_TO_ATTACKER`, each `CAPTOR_RESCUE_INTERRUPTS_AFTER_REFUSAL`
variant (a)-(d) and `CARRIER_REACH_NO_FLIPFLOP` - are judged one by one: a failing row logs
`ROW FAIL <name>: ...` and lifts its own state, and the file throws once after the last, so a run
on the base DLL states each row's verdict.

On unchanged code the file stops on its first assertion: `BlacksiteCombatPolicy` authors no
`ThreatRadius`, so none of the arbitration surface exists to drive.

Honest limits: Vision is a fixture boundary
(`TryFindCombatTarget` is replaced by the fixture's contact) so the file tests arbitration and not
acquisition, which `ReactiveChecks` and `PlayerKnowledgeChecks` already own; the
`SHIP_GUARD_TARGETS_SQUAD_ROW` row lifts that boundary for itself. The squad table is NOT a
boundary (#1293 R1): the member has no squad director here, so only its accessor `TryGetWorld`
answers with a fixture-owned `BlacksiteWorldModel`; every row is written through the table's own
`Saw`/`Heard`/`Told`, expires through the table's own `Expire` (what the director's pass runs), and
`ThreatProximity` reads it the production way. Order resolution, the withdrawal body and the entrance body are
fixture boundaries in the style `BehaviourChecks` established. Locomotion is not simulated: a
close-in is judged by the goal it issued, not by walking it. The rifle's blocked search is driven by
the third step of `REPORTED_CONTACT_ADVANCES` (#1271 S3a): with the report row expired through the
table, no cover and
no approach report `ApproachBlocked` and raise no combat dwell, so Combat yields the think to duty.

The #988 F06 block exercises three production boundaries a member that may not attack walks
through. `HoldFireWithFreeHands` is the entry point — called on an evade frame — and drops the
engagement (`ReleaseEngagement`) without touching the member's memory, which since #1293 R1 is the
engaged world row: `HoldsTargetRow`, the acquisition identity, the row's `Position` and his own
`MemberSawAt` all survive, and so does `HasCombatIntent`, so the rifleman's
suppression window is never zeroed by an evade oscillation. `ReleaseEngagement` clears the
targets, the close-in and any deferred swing, but deliberately leaves the row. `ClearTarget` is the
full reset — it calls `ReleaseEngagement` and then drops the engaged row key — and is reached only on
genuine target loss (eligibility change, the row's own expiry after the table's 14 s
`MemorySeconds`, or a new selection). The
fixture verifies that eight evade/combat flips fire no round and cost none of the suppression
window, that the first ordinary tick after the evade ends suppresses the same point the
hold preserved (`MEMORY_IS_STILL_ACTIONABLE`), and that a contact last seen `MemorySeconds + 0.5` s
ago is gone from the table and the evade frame drops the engagement and `HasCombatIntent` with it
(`MEMORY_STILL_EXPIRES`). Since #1271 S3a the coil-head watch is facing and posture only: `WATCH_HANDS_ON`
pins that `TickMonsterReaction` returns false on a watch and selects no behaviour, and
`WATCH_KEEPS_THE_WEAPON` that the weapon stays where it was through the combat tick after it.

`#1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW` (pass 6 R3; the leash is a post, not a target gate): an
outside rifle ship guard stands 10 m from the fixture mission's ship rendezvous with his own sight
bit clear, while a squadmate (slot 1) holds a `Saw` row of a player 14 m from the guard and 24 m from
the rendezvous - past the 12 m leash, inside the 16 m `MaximumShotRange`. The guard's own
`TryFindCombatTarget` selects that player, the think's `[UAT][CombatDecision]` carries
`target=player:` and not `reason=NoTarget`, and every committed reposition goal and the agent
destination stay on the post (`CanGuardPursue` from the rendezvous). It fails if target selection
reads only the member's own eyes, if the leash becomes the guard's target range, or if
`OffGuardPost` stops holding him.

`#1293 R1 ONE_DECAY`: a contact the member's own eyes last had 10 s ago, in nobody's sight, is still
a row after the table's `Expire`; `ContinueWithoutContact` holds it, `HasCombatIntent` stands,
readiness is `Repositioning` and a search step is committed. Re-dated to `MemorySeconds` plus one
pass (14.1 s), the row is gone, `ContinueWithoutContact` is false, intent is false and readiness is
`NoTarget`. It fails on a 4 s `MemorySeconds`.

`HOP_KEEPS_THE_BATON_STOWED` (#1271 S6) puts a real 0.4 s interior crossing on the navigator,
publishes the rate its host would (no jump clip) and sets `_jumpingPose`. The hand owner stays
`Weapon`, yet an adapter acquire (`NoteAdapterAcquireServer`) and the stun-expiry tick
(`TickServer(disabled: false)`) over a live crawler order leave a stowed baton stowed with no
sequence bump. The same acquire on the ground then draws once.

## Sight samples the body (#874 S10.2)

`SightChecks.cs` runs last inside `HandoffChecks.cs` and emits
`PASS sight body sampling (#874 S10.2)`. It builds its own actor, its own player capsule with a real
gameplay camera at 2.3 m, and its own occluders on layers the query mask actually contains, and it
drives the compiled `HasLineOfSight`, `GetEyePosition`, `EvaluatePlayerSight`, the member's own
perception pass (`PerceiveServer`, #1293 R1) over a fixture-owned squad table and the table's
`BlacksiteWorldModel` rows against real physics. The consumer boolean is the member's sight bit on
the contact's row. Four cases:

- `S102_SIGHT_LINTEL`: a 0.3 m slab at y 2.1 m half way to a standing contact 3.5 m away must be
  visible, and it must be the CHEST sample that clears it, because the camera ray still loses to the
  slab from the lowered eye. A full-height wall in the same place is the negative control and must
  still blind all three samples.
- `S102_SIGHT_HYSTERESIS`: a contact oscillating across 14.90 to 15.20 m at 4.6 m/s, sampled every
  pass tick for 5 s while the member's own sight bit holds it, produces zero transitions of the RAW
  sighting - which is what `visible=` reports and what the score script counts.
- `S102_SIGHT_GRACE`: one blocked visual tick inside a run of clear ticks does not change the
  consumer boolean (the sight bit), while the line still records `visible=False, rays=none,
  grace=True`; past `VisualGraceSeconds` (the run prints 0.35 s) a genuine loss is reported; an
  unblocked tick reacquires immediately.
- `S102_PREDICTED_POSITION`: five consecutive sightings at 4.6 m/s give the row a 4.6 m/s velocity,
  0.5 s unseen predicts 2.30 m ahead of the last known point, 3 s unseen is capped at one prediction
  horizon (4.60 m), and a heard refresh predicts nothing beyond the point it heard.

On unchanged code the file stops on its first assertion:
`S102_SIGHT_LINTEL: a standing contact 3.5 m away behind a 0.3 m lintel at 2.1 m must be visible:
visible=False, rays=none, eye=2.18`.

Honest limits: `Time.time` cannot advance between two reflection calls in one headless frame, so the
pass clock is the `now` the fixture hands `PerceiveServer` - the grace arithmetic executed is the
production one and only the clock is the fixture's - and the prediction is driven through the
table's `Saw` with an explicit `now`. The diagnostics gate and the
server-authority gate are forced open, and `NoteSighting` is prefixed, so the `[UAT][Sighting]` line
contract (`visible` raw, `rays`, `grace`) is read directly rather than inferred. The 3 m navmesh
projection the combat controller's search applies to `PredictedPosition` (`SearchPoint`) is not
exercised here. The pure ranges, grace, eye-height derivation and prediction horizon are pinned
separately and without Unity in `BlacksiteReactiveRegression`.

## Action approach and completion (#874 S1.2)

ApproachChecks.cs runs from the duty-board fixture, so it has the compiled manifest, a live
NavMeshAgent on the same baked floor and a real PayloadCartController component. It checks that
every stop distance the planner can issue settles inside its own gate; that the navigator's three
arrival owners (landing corridor, world interaction, order approach) obey their precedence, that
each releases only its own slot, and that the last release lands on the spawn baseline stopping
distance while the member's own avoidance priority, applied once at bind, is unchanged (#874 S4).
NavigatorChecks additionally asserts from IL that the navigator has exactly one writer of
`stoppingDistance` and `avoidancePriority`, and (#874 S4.2) that the three arrival values stay
ordered under every combination of those owners.

## Physical NPC cart coupling (#874)

`-Check Transport` runs `ApproachChecks.RunPhysicalCoupling` with a real cart, a live
NavMeshAgent operator and real Unity collision sweeps. The actor starts on the baked floor
before its agent is created. Only unspawned authority, identity and outbound position
transport are fixture boundaries; cart movement and the motion owner's operator movement
remain production code.

The check measures operator movement and the gap to the cart's resulting handle. It then
blocks progress and requires bounded reverse attempts followed by release within the
four-second episode. Reverse-and-return movement must not restart that episode indefinitely.
The verified run measured a maximum handle gap of 0.020 m and release after 3.92 seconds.

`RunAdamanceOperatorStall` (#1305 C3) runs after the impassable-ledge row and prints two lines from
one run, in the coordinates of playtest 2026-10-03 Adamance (ExpandedFacility), where member 2 sat
coupled with `operatorRefused=True, reach=0.17, speed=0.00, refusedBy=none` and `planRefusal=stall`
for 100 s without a stall answer: a floor plate at y -219.56, the cart at the stall pose derived from
the logged handle (-5.03, 70.35) (centre (-5.86, 69.23), yaw 36.6, travel toward insideMain
(-8.36, -219.46, 65.89)), the operator attached on the handle. The obstruction is SYNTHETIC: what
refused the operator in Adamance was not logged, so an overhead beam the bake does not see (3 m
across the travel line, 0.3 m deep, its bottom 0.1 m over the highest cart collider or the cart's
motion volume - 1.55 m over the floor on the shipped prefab - and at most 1.9 m, its near face 0.45 m
ahead of the operator) lets the cart pass under it and refuses the operator's swept step (P1). It
reproduces the logged state, not the Adamance geometry.
The refusal is read base-neutrally (the operator 0.05 m or more off the handle for 0.5 s while
attached; none within 6 s fails as a setup error) and the ledger is played as in the other rows.

- `C3_ADAMANCE_STALL_RELEASES`: the pusher is released `blocked` within the ledger window + 0.5 s of
  the refusal. Red on base: plan-restart closing stamps report progress every second, so he stays.
- `C3_OPERATOR_REFUSAL_NAMED`: a `cart blocked` line with `operatorRefused=True` prints
  `refusedBy=P1:<step failure reason>:C3AdamanceBeam`. Red on base, which prints `refusedBy=none`.
  The row switches Blacksite diagnostics on and clears the wall-clock rate limiter once per simulated
  second so the blocked line keeps its 1 s cadence.

`RunNpcLeash` and the cart-only physics fixture are narrower checks. They do not replace
this coupled-body test or establish host/client synchronization in a live raid.

## Cart recovery rows (#1219 D3, #1293 R2, #1305 H1, H4, J1, J2, K1, K2, `CartRecoveryChecks.cs`, `MotorLatchChecks.cs`, `-Check CartRecovery`)

`-Check CartRecovery` runs the stuck-cart and magnet rows on the Transport coupling harness, without
the Transport rows ahead of them, and prints one `PASS CartRecovery (#1219 D3, #1293 R2 A1a, #1305 H1, H4, J1, J2, K1)`
line with each row's summary.

Since #1305 J2 the stuck memory is the record's, not the cart's: the manifest keeps one
`BlacksiteObjectiveAttempts` per record (`Attempts(objectId)`: `NoteBlocked`, `Stuck`, `StuckToken`
`none|armed|latched`). `Release` feeds it only for a Carried PlanRefused or NoProgress release with the
cart's route proof (`ProveNpcExitServer`): a proof disarms it, and #1305 K2 (R31) a refusal whose
blocker is the motor's (`Physical`) arms it, a second one from the same pose and leg latching it; a
Door, WrongLeg or `None` blocker, PortalRefused and a Reserved release never write it. Cart release lines print the cause name (`cart released,
reason=PlanRefused|NoProgress|Separated|HolderLost|...`), and the board (`SelectOperator`) offers a
Stuck record to nobody.

- `J2_RELEASE_INFO_LINE` (#1305 J2, `ReleaseInfoLineChecks.cs`, run first): a NoProgress release of a
  Carried cart (the monitor's `AnswerStalledRecord`), with the UAT diagnostics muted, writes exactly
  one Info line `PAYLOAD_RELEASE cart=<id> holder=<member> cause=NoProgress -> Available ...` to
  `ContractsBootstrap.Log`. On base 9e38df83 it fails on its own assertion: base writes no such line.

The cart-lift world's stand-in ship matches the real grounded hull's magnet (#1305 H1): a
`GiantCylinderMagnet` with a `MagnetPoint` child 6.34 m over the ground and 4.28 m out on the +x
flank, its `forward` outward; the hull box behind the magnet face is raised to deck height
(3.88-7.5 m), so the ground under the magnet and the deck is open. The stand-in is registered as
the round's active mission (`BlacksiteHardDriveObjectiveService.RegisterMission`, spawned and
initialized for a Payload contract) for the row and unregistered after it. Its station pose
(`_landingPosition`, `_landingRotation`) is its own pose, its `_footToDeck` is zero (the root stands
on the plate) and its `_magnetPoint`, which a spawned ship resolves in `OnNetworkSpawn`, is set by
reflection; the soldiers' release stands at `CargoDeliveryPoint` (#1305 H1 D23: the magnet-side dock
approach). The magnet field the rows measure is `MagnetRule.InField`: the outward half-space, within
10 m (3-D) of the MagnetPoint (R20, D20).

- `D1219_STUCK_CART_ANSWER` and `R2_A1A_PLAYER_STAGING` keep their subjects (the answer to a latched
  stuck memory, seeded by two `NoteBlocked` calls from one pose, after which `SelectOperator` offers
  the record to nobody; Staged measured every tick whoever pushes) with Staged measured in the magnet field, and
  their dock is the new rule's: the lever on (`PullMagnetLeverServer`), the cart pulled, attached
  and seated, the record Loaded only once seated. The player-staging case 2 runs with the lever off.
- `H1_MAGNET_SIDE_DOCKS` (R20, R21, D20): a staged cart on the ground with its MagnetPoint 9 m
  (3-D) out on the magnet side, the lever on, one board tick (`TickRendezvousLoading`, `Refresh`)
  and one fixed step per 0.02 s. It must be seated within 6.0 s; while its MagnetPoint is more than
  1.05 m horizontally from the dock point (MagnetPoint + outward x 0.04) its root may not rise more
  than 0.5 m over its settled height; after the seat the record is Loaded and the MagnetPoint is
  within 0.1 m of the dock point. The lever is resolved by reflection, so the row also runs on a
  build without it: there the manifest's own magnet engages the staged cart (within 8 m of the
  rendezvous) and its flight lifts it where it stands, and the row fails with `the cart rose ...`.
- `H1_MAGNET_FAR_SIDE_STILL` (R20): the cart on open ground under the raised hull, its MagnetPoint
  4 m horizontally inward of the magnet's (inside 10 m, behind the face), the lever on: in 10 s it
  moves less than 0.05 m and is never claimed.
- `H1_MAGNET_OUT_OF_REACH_STILL` (R20, D20): the cart on the magnet side, its MagnetPoint 14 m (3-D)
  away, the lever on: in 10 s it moves less than 0.05 m and is never claimed.
- `H1_PLAYER_SHIP_SILENT_DOCK` (R20, R21, D21): no Blacksite mission; a `FixtureRound` StartOfRound
  with `magnetOn` and a `magnetPoint` 2.4 m over the ground, forward outward; the cart's MagnetPoint
  8 m (3-D) out on the magnet side, driven by its own fixed step. Within 6 s it is delivered with its
  MagnetPoint within 0.1 m of the dock point, and no `HUDManager.DisplayTip` and no
  `ShowPayloadTipClientRpc` is raised. The reward spawn and `PayloadContract.NotifyDelivered` (round
  statics) are skipped as fixture boundaries.
- `R2 WriteOffDeckMemberIsTransient` (case 3 of `R2_STRANDED_NOT_LOADER`): after the recall,
  `WriteOffUnhauledCargo` counts every member `CouldEverLoad` admits (alive, not boarded, not
  stranded) and never a term of the moment the loader dispatch adds. With the only living member on
  the deck (aboard, not boarded, not stranded) no loader is reserved and the staged prop is not
  written off; set on the ground (standing in for his Egress order completing) he is reserved as
  the loader on the next dispatch. With the only member stranded the prop is written off (`no
  living member can load it`); with one free member outside it stays Staged and owed.
- `G4_R2_HANDLE_REFUSED_LEASE_ENDS` (#1305 G4, replay of `LogOutput.log` playtest-2026-10-04-1003
  L19109-L26939): the cart stands at the log's outside pose with its handle over a plate edge, so
  every ring candidate is refused (`outside handle relocation budget`), and the 33 m route to the
  loading point crosses a wheel-width plank, so the cart's own `ProveNpcExitServer` refuses it and one
  `NoteBlocked` on the record's `Attempts` with that proof (its blocker `Physical`, the ledge) arms the stuck memory.
  Member 2 holds the lease after the recall and the withdrawal. (a) His pickup order goes to the
  handle, never the cart's own Live row. (b) Refreshed one observe at a time, the lease ends on its
  own progress fact within `BlacksiteMotionMonitor.WindowSeconds / 0.5` observes: `no lease
  progress in N observes ... handle=NoDeliverablePose ... cause=ApproachRefused` with no `cartRoute=` (#1305 K2:
  `EndStalledCartLease` runs no cart proof) and `event=closed ... cause=ApproachUnreachable`. (c) A Reserved release
  never writes the stuck memory (PortalRefused never latches it either), so it stays armed, never latched; the
  record is Available (`withdrawal=none`), not written off, nobody dead, and the next Refresh leaves it so. (d) The
  cart is still owed, so `BlacksiteExtractionSequence` holds at CargoLift. (e) With the record set Carried by the
  same withdrawing holder, his order is Extract to `CargoDeliveryPoint`, not Board. On the base DLL (f7271c8c) (a)
  fails first: the withdrawal suppresses the holder's pickup order (`TryCargoLoadingOrder gave no order`; #1305 H4
  renamed the method `TryCargoOrder`).
- `H3_NO_PLAN_RELEASES` (#1305 H3, R18, R23): a device that reports no plan is no progress, and the
  cart's goal is its leg (#1305 K1, R30), which every Carried `Refresh` publishes to the record's delivery
  point; none is no plan. Part 1 (dwell yield): the stand-in's station pose moves 17 m so the delivery point
  (`MagnetDockApproach`) is a goal on the near plate the cart can reach, seeded as the
  production Ladder records it (last and issued destination) and as the cart's leg (`PublishNpcLegServer`); the holder couples through
  `TryAttachNpcServer`, the record is set Carried, and the cart steps (at most 250) until it is
  Following or Searching with a positive `_driveTargetSpeed`. `PauseForDoorInteraction` then yields
  the coupling (`_npcCoupled` false, still attached) and `EndPayloadCoupling` drops the last
  destination (`_hasLastDestination` false). After `EndDwell`, 25 steps each followed by a `Refresh`
  (observe gate cleared): still attached, Carried, no `cart released` line, not Blocked, a positive
  commanded speed on every step and the handle moved. A goal that changed or vanished drops the
  plan and stops the pair, so this reads the plan toward the issued goal; the distance to it is not
  read, because this plan opens with a turn-round whose first leg leads away. Part 1b (no leg): the cart and
  holder stand inside with no entrance in the round (`ResetRoundCache`), one `Refresh` publishes the leg to the
  outside delivery point and finds no door, step until Blocked (at most 10), one `Refresh`: (a) released,
  (b) `cart released, reason=PlanRefused ... planRefusal=noGoal ... cartRoute=none` with the stuck
  memory unarmed, (c) `event=closed ... cause=NoCartRoute`, (d) Available, (e) `OccupiesHands`/`IsPushing`
  false. Part 2: the seeded goal lies across a 3 m pit joined by one walkable-area off-mesh link; coupled,
  stepped until Blocked (at most 10) and refreshed once, the cart route is refused
  (`planRefusal=noCartRoute:`, the summary names the token). That one `Refresh` first republishes the cart's leg to the
  delivery point (the dock approach, back on the far plate across the same pit), so the release proves the cart's route to
  the dock, not to the seeded pit goal; its link refusal (`cartRoute=noCartRoute:`) names no motor blocker
  (`blocker=None:none`, #1305 K2 R31), so the stuck memory stays unarmed and the attempt is charged `outcome=Failed`;
  (a)-(e) again. Part 3: the same pose refused again (the dock again) still arms nothing: Available, `outcome=Failed`,
  `withdrawal=none`, and `SelectOperator` still offers the record. On base dec23d91 part 1 fails first (every
  earlier CartRecovery row passes): `part 1 (dwell yield): once the dwell ends the pair must drive
  on with its plan toward the issued goal ...; attached=True, phase=Carried, state=Idle,
  slowest=0.00, travelled=0.00 m`. There `IntendedGoal` was the holder's own position, so after the
  dwell the pair "arrived", dropped its plan and commanded no speed.
- #1305 H4 (R24, orders follow the record) drives the production planner pass (`MarkAllDirty`, `Tick`)
  and reads each member's order through `TryGetOrder`; each row prints its own `PASS <row>` line.
  `H4_LOST_RECORD_BOARDS`: after the recall the soldier holding the cart is ordered to the delivery
  point and stands there (two passes: the issue and his arrival's replan); the cart then fails (its
  `_failed`, the kill zone's write) and Refresh writes the record Unavailable; one pass later every
  member's order is Board. `H4_LEVER_PULLER_DOCKS`: the cart Staged 9 m out in the field with the lever
  off; one pass orders exactly one of two free members to the lever (RecoverDrive to `MagnetLeverPose`);
  stood there, the next `TickRendezvousLoading` pulls it (`magnet lever pulled by member=`), the magnet
  docks the cart to Loaded and one pass later nobody holds the lever order. `H4_PINNED_PULL_WRITES_OFF`:
  the lever on and a wall flush against the cart's motion box on the dock side (the cart's `_magnetPull`
  must be non-zero, so the magnet is pulling and the wall holds it); each observe opens the 0.5 s gate
  (`_jobObserveAt.Remove`), runs one loading tick, Refresh and 25 cart fixed steps; the record
  is written off (`cargo abandoned ... cause=NoCartRoute`) on observe 16 to 18 of the pull, never before
  observe 16 (`WindowSeconds / ObserveSeconds`), and one pass later nobody holds the lever order. On bases
  dec23d91 and 611ffa00 each fails on its own message: the carrier keeps `Extract` to the delivery point; both members
  get Board, nobody the lever; the cart stays Staged after 24 observes.
- #1305 K1 (R30, one leg at a time): an inside plate (cart, coupled pusher, inside main door) and an outside plate (ship,
  dock approach, outside main door) in one bake with no navigation between them, the doors paired and the entrance cache
  rebuilt (`ResetRoundCache`; its next read finds every `EntranceTeleport`); the record Carried inside, the pusher the squad.
  `K1_R30_INSIDE_LEG` (replay of the R23 refusal loop): one planner pass before the recall (the planner's own Carried branch
  answers: `TryCargoOrder` derives nothing before it), then the recall, the planner's `Release` of the carrier's plan state
  (his intent is unchanged, which a pass refreshes in place) and one more pass (`TryCargoOrder` answers); the first order seeded
  on his navigator, 3 s of cart steps with a `Refresh` every 0.5 s; (1) no `noCartRoute:path`, no PlanRefused release, no
  `NpcPlanRefusal`, (2a) the planner Carried branch's order and (2b) `TryCargoOrder`'s are each the inside door's far side, not
  the dock, (3) `NpcLeg` is inside, crosses at the fixture door and ends at its approach, (4) the handle moved 1 m toward it,
  (5) `ReleaseNpcPusherServer(PlanRefused)` on the still-coupled pair returns true and its `cart released` line says
  `cartRoute=proven`: the release proves the cart's route to its own leg (the inside approach), never to the outside dock.
  (1) comes first so a motor that proves the outside order from inside fails on it.
- `K1_R30_CROSS_TO_DOCK`: the same world, recalled, hauled to the entrance hand-off band (at most 8 s; the pusher must end
  inside the band, so the pair's own haul brought the cart to the door), crossed through
  `TransferThroughEntranceServer`; the cart is outside, its leg the dock's (no crossing, within 0.5 m of `CargoDeliveryPoint`),
  the order is the dock, 3 s more move the handle 1 m toward it; (detour) a hazard detour seeded as the motion ladder records one
  (`RecordIssuedDestination`, `NoteIssuedGoal` of the order with `DetourLeg`, the last destination) at a reachable point 5 m beside
  the handle-to-dock line becomes the motor's plan goal (`_npcPlanGoal`) within 1 s, not the raw dock (#1305 H C3); and no line
  of the run is PlanRefused or `noCartRoute:path`. The (detour) step is green on the base by construction (the base motor steered
  to `IntendedGoal`); its proof is the mutant that removes K1 C5 (the motor's `HazardDetour` goal).
- `K2_LOCKDOWN_GATE_DOOR` (#1305 K2, R31, `MotorLatchChecks.cs`): a closed Containment lockdown gate stand-in across
  the cart's route, the goal beyond it the cart's leg in its own world (`SeedGoal`: `PublishNpcLegServer`); two same-pose
  releases each name the leaf a `Door` blocker and wait (unarmed, Interrupted, Available, no failure, 2 s floor); once
  the gate opens the route proves and the same pusher hauls the cart through. The base latches on the second release.
- `K2_WRONG_LEG` (#1305 K2, R30): the cart outside, its leg published there to the delivery point across a gap with no
  navigation; after the haul and before each ledger answer its replicated world is flipped inside with no crossing, so
  the leg stands in the other world. Two same-pose releases run no proof, name a `WrongLeg` blocker, log one
  `PAYLOAD_WRONG_LEG` warning each (`cartWorld=inside legWorld=outside`) and wait unarmed. The base proves the route to
  the leg's goal, arms, then latches.
- `K2_RESERVED_STALL` (#1305 K2, R31): G4's world with a clean memory; two Reserved holders who never reach the
  handle end their leases (NoProgress, or ApproachRefused on NoDeliverablePose) with no `cartRoute=`, the memory
  unarmed and the record Available. The base's lease end proves the cart's route, arms, then latches.
- `K2_APPROACH_STALL` (#1305 K2, R31): the K1 world, recalled, one planner pass's order on the carrier's navigator; the
  pair hauls its inside leg (`K1Haul`, at most 20 s) until the pusher stands within the motor's arrival band
  (`NpcPlanArriveMetres`) of the leg's goal, the inside door's approach. Nothing ticks the navigator, so no entrance task
  starts the crossing; the steps go on with one `Refresh` per 25. Each variant, on a fresh world: released within 18
  observes of the arrival, held through the carry job's 15th observe with no new best and let go on its 16th to 18th
  (`[UAT][Job] ... no crossing at the approach in N observes, ..., sealed=<bool>`), the cart's line and `PAYLOAD_RELEASE`
  naming the cause and blocker with `cartRoute=atApproach` (no proof), the record Available, stuck `none`, no
  PlanRefused line. (A Door) the lockdown on (a Core `LockdownGates` on an inactive host as its one instance,
  `_lockdownActive` set, read back through `SealedByLockdown`): `PortalRefused`, `blocker=Door:none`,
  Interrupted, no failure, retry at the 2 s floor. (B None): `NoProgress`, `blocker=None:none`, Failed, one failure,
  retry at or past the floor. The base never releases the arrived pair: each variant fails on its release.
- `CartRecovery/CartScanNode` (#1305 J1): the cart is scannable. The production runtime prefab setup
  `ContractAssetLoader.PreparePayloadCartPrefab` runs on a copy of the shipped `PayloadCart` (an
  empty stand-in without `-contractsBundlePath`), parked under an inactive holder so nothing it adds
  wakes, as on the prefab asset. The copy must carry a direct child `ScanNode` on the ScanNode layer
  (22) with an enabled trigger `SphereCollider` r=0.42 centred at local (0,0.95,0), and a
  `ScanNodeProperties` reading `PAYLOAD CART` / `sealed cargo`, nodeType 0, range 1-20, line of sight
  required, creatureScanID -1, scrapValue 0 (the #1702 S18 Fixture policy row). Boundary: this editor cannot
  `AddComponent` the installed `ScanNodeProperties`, so when production throws there, the fixture
  subclass (seeded with sentinels, including no line of sight) goes on the node production built and
  production runs again, writing every field; every asserted value is production's write. Prints
  `PASS CartRecovery/CartScanNode: header='PAYLOAD CART' nodeType=0 maxRange=20 radius=0.42`. On base
  9e38df83 it fails: `the prepared PayloadCart has no scan header 'PAYLOAD CART' (header=missing):
  PreparePayloadCartPrefab gave the cart no ScanNode child`.

## Objective approach point and container (#874 S6.2)

`ObjectiveApproachChecks.cs` runs from `HandoffChecks.cs` after the duty-board chain and bakes its
own floor, so it owns everything it touches. It rebuilds the 2026-09-09 geometry: a real
`BreachContainerController` on a hollow shell with the run's measured 2.60 x 2.58 x 3.05 dimensions
(`LogOutput.log:3262`), a `LockAnchor` child on the front face at 0.52 of the height exactly where
`BreachContainerController` puts it, and the drive transform at the run's own local offset
(-0.48, 0.14, -2.03), 2.03 m behind the door. The production
`BlacksiteObjectiveManifestController.TryPickupApproach` is the method under test, invoked on a real
manifest with a real mission, real colliders and a live `NavMeshAgent`.

`PASS objective approach (#874 S6.2)` covers: the failing reproduction, inverted (the point published
for a sealed container from 14 m away is no longer inside it and is a spot a body fits in); the
closed-container goal being the lock ring, sampling onto navmesh, routing `PathComplete` from the
spawn and sitting 0.80 to 1.10 m from the lock anchor; the 0.30/1.70 lock contract settling inside
the interaction's own use range from the worst case its stop permits, where the 1.10 m movement
default settles outside it; the point cache invalidating when the barrier's state flips, in both
directions, with only the query throttle released by hand; the open-container goal moving to the
drive's own ring and satisfying the 0.80 m pickup gate from its 0.30 m stop; and a walled-in lock
being refused rather than approached, spending one of the three local probes only when the operator
is in the same world and within six metres.

Not covered here, because the headless editor has no frames: locomotion, and therefore the actual
arrival at either point. Not covered at all yet: the cache-override (`ShadowRaidCargoCrate`) half of
the barrier resolution, which is the same code path with a different anchor, and the live
`[UAT][Interaction] ... reason=` text of every objective-override failure, which is compile-verified
only. `artifacts/s62-evidence/failing-reproduction.txt` holds the pre-fix run.

### W2-S2 rows and the `ObjectiveApproach` group (#1788)

`-Check ObjectiveApproach` runs `BlacksiteObjectiveApproachChecks.Run` and then
`BlacksiteObjectiveLeaseChecks.Run` (`ObjectiveLeaseChecks.cs`) on the boundaries
`HandoffChecks.Run` hands them: the registry's host gate and soldier collection, the soldier's `Awake`
and threat-look transform, and the real `BlacksiteSoldierAI` `next`, with `StartOfRound.Instance` restored
before the classes run, as the All path does (its boundaries' `finally` precedes its objective calls). Both paths
build those through one helper,
`BlacksiteHandoffChecks.EstablishSoldierBoundaries`; the All path calls the same classes in the same order
as before, plus the lease checks straight after the approach checks. Since #1788 W3-S2 the All path runs past #1206
(`NavigatorChecks.cs` `ride saves and takes position ownership as a crossing`) to these rows and on to
`PASS Blacksite native checks (All)`; this group runs them alone.
The group adds one boundary of its own: `NetworkBehaviour.IsServer` true, on a separate Harmony instance
removed in its `finally`. The mission's `SquadDirector` is null unless the mission is a server, and on the All
path an earlier fixture's leftover prefix supplies that; these classes never patch it themselves, so a
focused run without it stops with a `NullReferenceException` at the first `SquadDirector` write.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\BlacksiteLandingCombatChecks\RunNative.ps1 `
  -Check ObjectiveApproach -CompanyAssembly <checkout>\src\Y4NGZCompany\bin\Debug\Y4NGZCompany.dll `
  -CoreAssembly <checkout>\src\Y4NGZCore\bin\Debug\Y4NGZCore.dll `
  -ShipBundlePath <bundles>\runtime-assets\blacksite-ship.bundle `
  -ContractsBundlePath <bundles>\runtime-assets\lgucontracts.bundle `
  -EquipmentBundlePath <bundles>\runtime-assets\blacksite-equipment.bundle
```

Three rows follow the container block, each with its own `NavMeshData` 60 m off the main field (the
floor, plus the shelf for the first two, as bake sources; the colliders are built after the bake), its
own mission and manifest, and its own teardown. The item is made resolvable through the manifest's
static `Resolve` (no NGO `SpawnManager` runs here), so the open ring's pickup line really runs:

- `RaisedSupport` (Experimentation salvage 284, `A LogOutput.log:5333`: all 36 candidates `navmesh`, the
  support 1.91 m above the walkable floor). A 1.20 x 0.45 m shelf top 1.91 m over the floor, the item
  0.03 m over it and 0.10 m behind the front edge, the operator 4.5 m out on the open side. Asserts on
  production: `SupportFloor` is the walkable floor (within 0.05 m), `TryPickupApproach` publishes a point
  on that storey (within 0.1 m), within the ring's reach of the item, `CanOccupy` holds there, and
  `PickupLineRefusal` from the settled pose (point + `up * agent.baseOffset`) is null. The failure text names
  the mechanism: `no standing point published; support floor y=... (shelf top ..., walkable floor ...)`.
  Measured: navmesh begins 0.71 m from the floor under the item and none on the shelf; the support floor is
  y=0.00 and the point is published at y=0.05, 0.80 m from the item.
- `UnreachableSupport`: the same with the top 3.60 m over the floor, beyond the 3.25 m pickup reach
  (eye 1.2 + line 2.2 - lift 0.15). `SupportFloor` stays on the shelf top, and three
  `TryPickupApproach` calls (throttle cleared between them, operator local) all return false, each with
  `no local standing point on target support floor`, spending exactly 3 of the 3 local probes that the
  manifest turns into `ApproachRefused`.
- `BlockedPickupLine` (Dune salvage 324, `D LogOutput.log:4977-4979`: a published point whose pickup line
  the gate refused `blocked by BathroomTileMesh layer=8` every tick). Item on open floor, a 1.6 x 2.0 x
  0.05 m panel 0.40 m from it across the operator's arrival bearing (a 0.45 m centre leaves the
  first-spoke candidate 5 mm clear of the 0.32 m body sweep), baked into no navmesh, so the first-spoke
  candidate still passes navmesh and occupancy: both are asserted as the row's premise, with the panel
  blocking that candidate's pickup line (`blocked by W2S2PickupPanel layer=0`). The point
  `TryPickupApproach` publishes must have a null `PickupLineRefusal` from its settled pose; a ring that does
  not measure the line publishes that candidate and fails `published point's pickup line is blocked by
  <panel>`. Measured: published at (760.80, 0.05, 700.00), 0.80 m from the item, beside the panel.

The lease rows (`ObjectiveLeaseChecks.cs`, run straight after, on the same boundaries) print the same
`PASS objective approach (#1788 W2-S2 <Row>)` shape:

- `FailedStandRotation`: two NoProgress releases of an Approach-phase lease note both published points as
  failed stands, and the next point is at least `FailedStandMetres` (0.5 m) from both (P1-P2 0.80 m,
  P1-P3 1.39 m, P2-P3 0.80 m); a Travel NoProgress and a Threat release do not add to the history
  (`failedStands=2` after both).
- `AccessRefusedAfterArrival`: a real resolved target, a settled carrier at the published point and a
  retained blocking panel. `Refresh` holds the Reserved lease through 15 observes and releases NoProgress
  on the 16th (`WindowSeconds / ObserveSeconds`), noting one failed stand, and the next point is 1.13 m
  from it with a clear pickup line.
- `ClosedBarrierHolderKept`: a real closed container, its lock stand published; the holder at the stand keeps
  its Reserved lease through 20 observes with no failed stand noted.
- `FailedStandFallback`: a physical U-shaped pocket whose production `TryStand`, `CanOccupy` and
  `PickupLineRefusal` leave exactly three admissible candidates (heading 0, r = 0.80 / 1.20 / 1.60 m). Two
  real NoProgress releases of Approach-phase leases cover all three within the 0.5 m failed-stand radius.
  The ring still publishes a stand: the first admissible one, as the last-resort fallback, settled, occupiable
  and line-clear, with no probe charged (0 -> 0). A later NoProgress stall closes the attempt and spends one
  failure within the limit (2 -> 3 of 6).

Each prints `PASS objective approach (#1788 W2-S2 <Row>): ...`; the group ends with
`results.txt: PASS focused ObjectiveApproach`.

## Objective reachability refusal (#950 S11H U2)

`ObjectiveReachabilityChecks.cs` runs from `HandoffChecks.cs` after `ObjectiveApproachChecks` and
`ObjectiveLeaseChecks` (the lease rows run between the two), whose shell geometry and lock-anchor placement it mirrors and whose
`BreachContainerController.NetworkId` patch it waits for to be unpatched. It bakes its own 40 m floor
and builds two sealed containers: a control standing on that floor, and the 2026-09-10 Test 3
reproduction 45 m out in rock with its lock anchor 1.34 m up the front face, where the resolver's own
unchanged 4 m anchor sample finds no navmesh at all. The production
`BlacksiteObjectiveInteraction.TryResolvePendingObjective` is the method under test, constructed
against a real `BlacksiteRetrievalMissionController`, real colliders and a live `NavMeshAgent`.

`PASS objective reachability refusal (#950 S11H U2)` covers: the control, which still resolves to a
standing point beside its lock that samples onto the navmesh, routes `PathComplete` and is issued
exactly once; the failing reproduction, inverted (the unreachable lock is refused instead of having
its raw anchor published, which used to route `PathInvalid`); zero `NavMeshAgent.SetDestination`
calls for the refused case, counted through a Harmony prefix the way `DutyChecks` counts through
one; the refused case leaving target, kind, destination and align anchor all empty, so no task can
be built from it; the refusal carrying a reason that names the sample radius that found nothing,
while a successful resolution carries none; and the deleted fallback, asserted as deleted:
`ResolveNavMeshPosition` no longer exists and `TryResolveNavMeshPosition` returns false with no
position rather than the position it was handed.

Not covered here, because the headless editor has no frames: locomotion. The objective-level
unreachable rule itself (#1305 C4: the releasing holder's own route from where he stands, asked only
for a holder in the objective's world; #1305 G1 D19: only an Unsupported route at the second failure
or later writes off, a PartialFrontier never) is covered natively by the `Raid` group's Burrow row
(`RunBurrowReach`: an outside holder makes no verdict) and `MineshaftPartialHolderRearms` (a
PartialFrontier holder re-arms at 1/6 and 2/6; an Unsupported one is written off at 2/6, once) and
`DivideWriteOffSalvage` (a holder with no standing point: Available at 1/6, written off at 2/6), and
its write-off and return-rule halves by the Unity-free `BlacksiteJobLifecycleRegression` rows
`#1305 G1 (R19) PartialNeverWritesOff` and `BurrowNothingAboardIsNotDone`. The re-resolve in
`EscalateUnreachable` is reached but not asserted; its fall to the fallback objectives is asserted by
`DivideWriteOffSalvage`. The
`[UAT][Interaction] ... result=refused` text itself is compile-verified only, as the rest of that
line already is. `artifacts/s11h-u2-evidence/failing-reproduction.txt` holds the pre-fix run.

## Doors: discovery on the route, the crossing on real frames (#874 S8.7, #1179 P03, #1233 S5)

`-Check Doors` runs `PathGateChecks.cs` and then `DoorRouteChecks.cs` (both also run inside
`HandoffChecks`) and prints `PASS focused Doors`; the two `PASS` lines are in the Unity log.

#1233 S5 deleted the door task's own machinery: the capacity-one Door lease and its queue fan, the
12 s approach deadline that ticked while a member was queued, the per-run refused-gate blacklist and
the three competing success verdicts (vanilla open flag, gate-body movement, aperture sweep). The
rule now is that a door on the intended route is passable for planning; a body held on that route
(`BlacksiteNavigator.BodyHeldOnRoute`) asks the hand once per frame for an operable gate within
reach along its own path, the hand operates it through vanilla's replicated API, and the navigator
re-asks the route from the route's end (`BlacksiteMotionPolicy.StandsAtRouteEnd`). Nothing here
reserves, queues, approaches or confirms.

`PathGateChecks.cs` (`PASS path gate discovery (#874 S8.7 / #1233 S5)`) proves the discovery half
of `BlacksiteDoorInteraction.TryCreatePathTask` on a member standing within the hand's reach of a
gate with a live path in hand, against the real `collidersAndRoomMaskAndDefault` 0x42000901: the
2026-09-09 run's 0.62 x 12.10 x 21.36 m slab under its animated root is a gate while an
`isTrigger` volume, a body on layer 24 and an open bool gate are not; a solid layer-9
`AnimatedObjectTrigger` with no `DoorLock` (the Rubber Rooms `TheDoorOfFUCK/Trigger1` shape) is
not nominated on either layer; a trigger owns a collider only under the animator it drives,
however deep; a `DoorLock` on its own layer-9 `DoorMesh/Cube` leaf (the shipped prefab shape,
`BuildLockedDoor`) and a `DoorLock` three levels above a layer-9 leaf named `Slab`
(`BuildBulkheadDoor`: `Bulkhead/Frame/Panel [Animator]/Slab`) are both found with their triggers;
a locked door is offered like any other (#1305 E3: a lock is not a wall); and a gate beyond reach is
not in hand.

`DoorRouteChecks.cs` (`PASS doors: the navigator routes, the hand actuates (#1233 S5)`) is the
crossing on geometry the author has not seen (rule 8). It bakes a floor split by a wall with one
doorway, stands the bulkhead in it with its `NavMeshObstacle` across the gap, and locks it with
vanilla `LockDoor`, so the carving takes the only route away and every path to the far goal is
`PathPartial`. Four production `BlacksiteSoldierAI` members on live agents are driven the way
`Update` drives them (`MeasureActualMovement`, the navigator's `TickMaintenance` - where the hand
lives - then the duty request through `SetDestinationThrottled` at leg start and on each
`RequestDecision` the member raises) on
real 60 Hz player-loop frames with one shared far-side goal. Row 1: all four cross; the hand
unlocks and opens the door exactly once (`DoorLock.UnlockDoorSyncWithServer` / `OpenDoorAsEnemy`);
no `[UAT][Interaction]` line reads `phase=Failed` or `reason=none` with a failure. Row 2: the same
door already open is walked through with nothing operated and no Interaction line. Row 3: a carved
slab with no `DoorLock` and no usable trigger is not treated as an open door - nobody crosses,
nothing is operated, the route stays partial and at least one member is held at the route's end
for the motion monitor to judge. Declared boundaries: `IsServerAuthority` is forced (no
`NetworkManager`, so the vanilla RPCs run their local half), `TriggerAnimationNonPlayer` is
prefixed to flip `boolValue` and arm the leaf's travel, and the door components' lifecycle
callbacks are skipped. Host/client and late-join agreement remain live gates.

The source window is 2026-09-27 round 2 (`round2-vow-shadowraid.log:3149-3297, 6157-6300`): four
members bunched at one locked door, one holding the lease while it walked 12 s toward an approach
point and then printing `phase=Failed reason=none`, the next holders failing on the same tick with
their deadlines already spent.

`DoorHandChecks.cs` (`PASS doors are not walls (#1305 E3)`, `-Check Entrance`) replays playtest
2026-10-03-1702 (Divide, round 2): a corridor opens through one doorway into a room, the door is
`BuildLockedDoor` resized to the vanilla `SteelDoorMapModel` world dimensions (leaf 0.20 x 1.84 x
3.10 m, obstacle box 1.06 x 2.22 x 3.40 m), and the goal sits ~55 deg off the door normal, so the
locked door's carve ends the partial route beside the leaf on an approach the old toward-the-goal
tail sweep never reached. Phase A: one production member crosses, the hand unlocks and opens the
door once and prints one `[UAT][Door]` line with `locked=True, action=unlock, result=ok`. Phase B:
the same door re-locked with no `doorLockSFX` is still nominated and operated; vanilla `UnlockDoor`
throws before any mutation, the line reads `result=error:<Type>` and the door stays locked and
carved. With the deleted lock rejection restored, phase B prints nothing and fails.

## Modded doors: the control is a walk away (#1788 W4-S3, `ModdedDoorChecks.cs`, `-Check ModdedDoors`)

`-Check ModdedDoors` runs `BlacksiteModdedDoorChecks` (a focused group, not in All) and prints one
`ModdedDoors.<Row>: PASS|FAIL|UNRESOLVED ...` line per row, after that row's `ModdedDoors.<Row> [UAT][Door]`,
`[UAT][Interaction]` and `[Bundy]` lines, then `PASS #1788 W4-S3 ModdedDoors: 18 rows ...`; any FAIL or
UNRESOLVED row fails the group. It loads the REAL prefabs from the installed bundles RunNative passes
(`-GenericBunkerBundlePath`, `-WesleySewersBundlePath`, `-WesleyFracturedBundlePath`,
`-WesleyAtlanticBundlePath`, `-SubSystemsBundlePath`, defaulting to the Test 3 profile's
`Generic_GMD-Generic_Interiors\generic interiors bunker.lethalbundle`,
`Magic_Wesley-WesleysInteriors\sewers.lethalbundle`, `fracturedcomplex.lethalbundle` and
`atlanticdungeoninterior.lethalbundle`, and `DemonMae-SubSystems_Interior\dungeon_subsystem.lethalbundle`); a
root that is not a container asset misses `LoadAsset` by name, so the bundle's assets are loaded and the root
taken by name. A missing bundle or root is its row's UNRESOLVED line, never a pass. The Test 3 profile no longer
ships Wesley's Interiors, so at the defaults the four Wesley rows print UNRESOLVED: pass `-WesleySewersBundlePath`,
`-WesleyFracturedBundlePath` and `-WesleyAtlanticBundlePath` from a profile that does (the Pilot profile's
`Magic_Wesley-WesleysInteriors`). The bundles'
`AnimatedObjectTrigger` and `InteractTrigger` MonoScripts name the assembly `Assembly-CSharp`, which this editor
project never builds (the game's copy is a plugin here), so they load as missing scripts. Before Unity starts,
RunNative runs `ExtractModdedDoorControls.py` (`py -3`, else `python`; it needs UnityPy) on the same five bundles and writes
`<project>\ModdedDoorControls.txt`: every such component under the five roots, with its serialized fields and
persistent calls. The row puts each one back on its GameObject as the fixture bridge
(`FixtureAnimatedTrigger`, `FixtureInteractTrigger`) with those values. A call whose target is a behaviour this
editor cannot bind (JLL, WesleysInteriorTools) keeps its slot with no target. The row line reports
`triggers=rebound <n> (... fields, ... calls, ... untargeted, ... unset)`. When Python or UnityPy is missing, a
bundle is missing, or the extraction does not match the loaded prefab, every row prints UNRESOLVED. The group's
editor deadline is twenty minutes.

Each crossing row instantiates the prefab under an inactive holder, disables its foreign behaviours
(OccludeAudio, ScanNodeProperties, the modded scripts this editor cannot bind; AnimatedObjectTrigger,
InteractTrigger and NetworkObject stay, their vanilla lifecycles skipped), lays a fixture floor and a
wall whose one aperture the prefab's leaf fills, and bakes them as the dungeon bake does (agent type 0
at 0.35 / 1 / 55.9 / 0.8, min region 2). The prefab is a SpawnSyncedObject, spawned after the bake in
the game, so only the leaf's own carving NavMeshObstacle cuts the route: the row checks the route
COMPLETE before the instance wakes and PARTIAL once the leaf animator is still and the carve has
landed. SubSystems' gate has one obstacle, on its root, and it does not carve: its rows check the route
still COMPLETE through the shut leaves (the live dungeon's state), and only that obstacle's avoidance may
stop the actor. An actor whose agent stands past the leaves' plane while they are shut fails the row as
`fixture: the shut gate did not stop the <actor> ...`, never a pass. One actor starts on the control's side
with the goal across: a production member (BlacksiteDoorRouteChecks' host emulation), each frame running
MeasureActualMovement, TickMaintenance, then Brain.Continue's `TickActiveInteraction` (or
SetDestinationThrottled on the leg start and on each RequestDecision), then ApplyAgentMoveSpeed, for up to
30 simulated seconds at 60 fps; or, in a Stranger row, the Stranger (below) for up to 60. Vanilla
`TriggerAnimationNonPlayer` runs untouched; with no NetworkManager the replicated
`UpdateAnimServerRpc`/`UpdateAnimTriggerServerRpc` are counted per trigger and their Netcode body
skipped, and `PlayAudio` (it reads `GameNetworkManager.Instance`) is skipped. The hand refuses a trigger
that is not network-spawned (`notSpawned`), and with no NetworkManager nothing is, so
`NetworkBehaviour.IsSpawned` answers true for `AnimatedObjectTrigger`s only (in the game the prefab is a
spawned SpawnSyncedObject); every other behaviour, the actor included, keeps its own answer. Each crossing
row line names the authored identity the leaf trigger replicates through, `netObject=<the nearest
NetworkObject at or above it in the real prefab>` (`unbound:<GameObject>` when this editor did not bind it,
read from the extraction's `network` records; `none` when the prefab has none). A crossing row passes on
(a) the actor within 1.5 m (horizontal) of the control while the leaf was still shut, (b) the leaf
trigger's RPC sent at least once and no forbidden trigger's ever, (c) `InteractTrigger.Interact` and the
player's `TriggerAnimation` never called, (d) the actor 1.5 m past the door plane and every leaf
collider off or 1 m from where it stood, both inside its budget (the actor keeps running after it crosses
while a telescoping panel such as the sliding door's `DoorR` finishes), (e) the actor's `action=approach, result=ok`,
`action=operate ... result=ok` and `action=confirm ... result=cleared` lines (`[UAT][Door]`, or the Stranger's
`[Bundy] Switch gate:`).

The Stranger is the production `BundyAIChainsaw` with its production `BundyDoorOpener`, never a stand-in: a
`NetworkObject`, then `AddComponent(BundyAIChainsaw)` disabled (Unity runs neither his `Start`, which reads assets
the fixture does not load, nor his or the opener's `Update`), his null `NavMeshPath` fields refilled down the class
hierarchy, a warped `NavMeshAgent` set up by his own `ConfigureAgent` (his authored 0.98 m/s walk, hence his 60 s
budget), `IsOwner` and `IsServer` set through the shipped setters, `isOutside = false`, and his private
`EnsureDoorOpener`, after which the opener is disabled. Each frame runs the opener's `Update` (the switch task asks,
claims and drives there), emulates his pursuit as `IssueRawAgentDestination(goal)` every 0.2 s while
`IsWorkingSwitch` is false (the three rows that run his real AI interval, below, skip this copy), then
`RunBaseAIIntervalIfSafe` (vanilla `DoAIInterval` hands the destination to the
agent). His lines come from a `ManualLogSource` the group puts in `BundyPlugin.Log` and restores afterwards. What
is fixture-side: `BundyAIBase.OnDestroy` is skipped (a headless teardown of finisher, blood and saw presentation
nothing built); the fixture DLL drops `BundyAIBase`'s instance-constructor `NavMeshPath` allocations as it does the
soldier's (`BlacksiteHandoffChecks.PrepareFixture`: the editor refuses them in a MonoBehaviour constructor), and the
row runs his class constructor first so his static path scratch is real. A Stranger member reflection does not
find fails the Stranger rows alone, `FAIL (<row>) production: <member> not found`; the soldier rows run on.

Native mutation proofs (`tests/mutations/run-mutations.ps1` with `-Check ModdedDoors` rows), all on `4b8a38ef`,
mutating `src/Y4NGZCompany/Escalations/_Shared/SwitchGates.cs` (six mutants) and three Stranger files
(`BundyAIBase.Core.cs`, `BundyAIBase.Actions.cs` and `BundyDoorOpener.Switches.cs`, one each), with RunNative's three
Wesley defaults pointed at the Pilot profile for the batch (the Test 3 profile no longer ships Wesley's Interiors):
the unmodified baseline passed all 16 rows, every mutant exited 1 with its expected text, every restore left its
file git-clean and the clean rebuild passed. Verdicts:
`C:\Lethal Company Modding\artifacts\Y4NGZCompany\1901-S6-switches\mutation\s6-batch-fix1\verdicts.txt`.

- W4S3-LocalPoke, PROOF: `Operate`'s
  `aot.TriggerAnimationNonPlayer(playSecondaryAudios: false, overrideBool: true, setBoolFalse: false);` replaced by
  `if (aot.isBool) aot.triggerAnimator.SetBool(aot.animationString, !aot.boolValue); else aot.triggerAnimator.SetTrigger(aot.animationString);`
  turns eight rows red on (b) "sent no replicated RPC": `GenericBlastDoorLever`, `WesleySewerCrankGate`,
  `WesleySlidingDoorOpenNotSlam`, `SubSystemsLeverGate`, `SubSystemsLeverGateStranger`,
  `GenericBlastDoorLeverStranger`, `SubSystemsLeverGateStrangerPursuit` and `SubSystemsLeverGateStrangerBattery`;
  `NotOurs` stays green. First run on the same code in `BlacksiteGateControls.cs`,
  rerun here on `SwitchGates.cs`.
- W4S3-VaultExclusion, PROOF: R8's `ExcludedOpenerNames = { "VaultChamberContainer" }` replaced by
  `ExcludedOpenerNames = { "NoSuchOpener" }` turns `WesleyVaultChamberLeftAlone` and
  `WesleyVaultChamberLeftAloneStranger` red on "the vault was operated" and "a vault leaf moved": each actor walks
  to the lever and raises the vault. First run on the same code in `BlacksiteGateControls.cs`, rerun here on
  `SwitchGates.cs`.
- S6-RuleA-stand, PROOF: `if (!HasArrived(body, stand)) return false;` replaced by `HasArrived(body, stand);` turns
  `SubSystemsLeverGateDisplaced` and `SubSystemsLeverGateStrangerDisplaced` red on (b)
  `fired with the soldier 3.00 m off the stand point` / `fired with the Stranger 3.00 m off the stand point`,
  (d) a leaf moved and (e) no `result=notAtStand` line.
- S6-RuleB-everyCall, PROOF: `AnimatedObjectTrigger[] triggers = binding.Calls;` replaced by
  `AnimatedObjectTrigger[] triggers = { binding.Calls[0] };` (only the bunker lever's own `FlickSwitch`) turns
  `GenericBlastDoorLever` and `GenericBlastDoorLeverStranger` red on (b)
  `the leaf trigger 'Open' on DoorManager sent no replicated RPC`, (d) and (e) (the confirm never cleared).
- S6-R4-carvingOnly, PROOF: `bool carving = false;` replaced by `bool carving = true;` (a leaf whose obstacles do
  not carve then keeps none and is no gate) turns all nine SubSystems rows red: `SubSystemsLeverGate`,
  `SubSystemsLeverGateStranger`, `SubSystemsLeverGateStrangerPursuit` and `SubSystemsLeverGateStrangerBattery` on
  (a) `never came within 1.50 m of SUB_GateDoor`, (b), (d) and (e) (Pursuit also on `(skip)`), both Displaced rows on
  `(stand)` (the actor never took the gate), both FarSide rows, and `SubSystemsLeverGateStrangerInterrupted` on
  `(approach) the emote never took the Stranger mid-approach` (he never takes the gate).
- S6-FarSide, PROOF: `if (ShutObstacles.Count == 0)` replaced by `if (ShutObstacles.Count >= 0)` (a leaf whose
  obstacles do not carve no longer refuses a stand path through them) turns `SubSystemsLeverGateFarSide` and
  `SubSystemsLeverGateFarSideStranger` red on `took the gate from the side with no lever`: the soldier and the
  Stranger both claim the gate from the side with no lever.
- S6-PursuitSkip, PROOF: in `BundyAIBase.Core.cs`,
  `(_doorOpener.IsApproachingDoorSaw || _doorOpener.IsWorkingSwitch)` replaced by `_doorOpener.IsApproachingDoorSaw`
  turns `SubSystemsLeverGateStrangerPursuit` red, alone, on (a) `the Stranger never came within 1.50 m of
  SUB_GateDoor while the leaf was shut (closest 6.60 m)`, (b), (d), (e), `(stand) his destination was moved off the
  stand point 86 times while the task ran`, `(task)` (his task ended `controlNotReached`) and `(skip) the pursuit
  resolver ran 96 times while the task ran`: the pursuit rewrites his destination to the shut leaves every interval,
  so he never reaches the lever.
- S6-BatteryYield, PROOF: in `BundyAIBase.Actions.cs`, `if (_doorOpener != null && _doorOpener.IsWorkingSwitch)`
  replaced by `if (false)` turns `SubSystemsLeverGateStrangerBattery` red, alone, on the same (a) (closest 6.60 m),
  (b), (d), (e), (stand) and (task) (`controlNotReached`), and `(route) the battery route wrote his destination in
  96 intervals while the task ran`: the battery route rewrites his destination every interval.
- S6-GiveUp, PROOF: in `BundyDoorOpener.Switches.cs`, `string refusal = _switchGaveUp.Contains(gate.Animator)`
  replaced by `string refusal = false` turns `SubSystemsLeverGateStrangerDisplaced` red, alone, on `(gaveUp) 0
  [Bundy] Switch gate: ... result=gaveUp lines in 25.00 s after notAtStand`: his route question answers
  `result=backoff` instead.

- `GenericBlastDoorLever`: `Entry Room Arrangement A`. Leaves `Blast Door Parent/DoorLeft/Cube` and
  `DoorRight/Cube (3)` with their `Navobs` carves; the press lever `SwitchManager/BunkerSwitchParent 1/
  Animator/Trigger` 14 m along the wall on the -x side; the leaf trigger is `DoorManager`'s `Open`,
  `ZapOpen` and `Powerdown` are forbidden.
- `WesleySewerCrankGate`: `SludgeObjective`, Variation1 kept (Variation2 and Variation3 set inactive:
  Wesley's seed picks one and their gates stand on Variation1's). Leaf
  `Variation1/SmallSewerGateContainer/SmallSewerGate/SmallGate` with its own carve; the hold crank
  `ValveTurnTrigger` (1 s) 13 m on the gate's +z side pulls `SmallSewerGateContainer` (`pull`).
- `WesleySlidingDoorOpenNotSlam`: `SlidingDoorAnimContainer`, authored open; the fixture sets the
  animator's `Slam` (a player shut it), plays it to its end and clears the trigger before the counts
  start. Leaves `TheRandomDoor/DoorL|DoorM|DoorR`; the control is `OpenTrigger` at the left post, the
  soldier starts on -z (the side the trap's touch triggers stand on) and the wall's soldier face is the
  leaves' plane. `Open` must send its RPC; `Slam` and `AutoOpen` must never fire. The row line lists each
  control's persistent calls (`bindings=`).
- `NotOurs`: the bunker arrangement with `Blast Door Parent` and `DoorManager` destroyed, so the lever's
  one remaining call flicks its own switch animator, beside a fixture slab 2.4 m away that carves the only
  route and that nothing opens. For 10 s: no bunker trigger sends an RPC or a non-player call,
  `Interact` and the player's `TriggerAnimation` stay 0, no `[UAT][Door]` operate line, the soldier is
  held at the slab (`BodyHeldOnRoute`) on the soldier's side and the route stays PARTIAL.
- `WesleyVaultChamberLeftAlone` (R8): Wesley's Atlantic vault, `SecondaryObjective`, down as authored.
  The root lever `PushLever/LeverPullTrigger` (hold 0.2 s) calls its own `leverpull` and `raise` on
  `VaultChamberContainer`, the trigger above the leaves `VaultChamber` (its carve) and
  `ObjectiveAnimationContainer/BigDoorLeft|BigDoorRight`. The soldier comes at the chamber's +x face, whose
  carve closes the wall's only aperture; the lever stands 10.8 m off that face, and the row checks its
  stand point is on the soldier's floor and reached on a COMPLETE path, so without R8 the hand walks there
  and raises the vault. For 30 s: every vault trigger at rpcs=0 and nonPlayerCalls=0, `Interact` and the
  player's `TriggerAnimation` 0, the leaves still (under 0.05 m), the soldier held short of the chamber face,
  the route still PARTIAL, no `[UAT][Door]` operate or confirm line, and at least one
  `[UAT][Door] ... action=approach, result=excluded` line. The line names `netObject=` like the crossing rows.
- `SubSystemsLeverGate`: `SUB_GateDoor`. The control is the root `InteractTrigger` (hold 3 s), the leaf trigger
  the root's bool `Open` on the root animator, the leaves `DoorR` and `DoorL` (each one's largest box, the 6 m
  panel). The frame is the root's non-carving obstacle (pivot its centre, aperture its z extent); the lever panel
  stands about 12.5 m back along the hallway on the -x side, the soldier starts at prefab x = -4 and the goal is at
  x = +8. Clauses (a)-(e) and the shut-gate premise above.
- `SubSystemsLeverGateStranger`: the same scene and clauses with the Stranger; (e) reads his `Switch gate:`
  approach ok, operate ok and confirm cleared lines.
- `GenericBlastDoorLeverStranger`: `GenericBlastDoorLever` with the Stranger: `DoorManager`'s `Open` must send its
  RPC (the gate opens, not only the lever's own `FlickSwitch`), `ZapOpen` and `Powerdown` never.
- `WesleyVaultChamberLeftAloneStranger`: `WesleyVaultChamberLeftAlone` with the Stranger, for the same 30 s and
  the same clauses but the route hold (he has none to read); at least one
  `[Bundy] Switch gate: ... action=approach, result=excluded` line, and no switch operate or confirm line.
- `SubSystemsLeverGateDisplaced` and `SubSystemsLeverGateStrangerDisplaced`: the SubSystems scene with the soldier
  or the Stranger until the body has stood within 0.6 m (horizontal, the stand rule) of the `stand=` its approach
  line printed and 0.5 s of the hold have passed; then it is warped 3 m back along the hallway, onto the navmesh on
  the lever's side, and held there. The row ends a second after the `result=notAtStand` line or the leaf trigger's
  first RPC, or at the actor's budget, and passes on (b) the leaf trigger at rpcs=0 and nonPlayerCalls=0, (c), (d)
  the leaves still (under 0.05 m), and (e) the actor's `action=operate ... result=notAtStand` line. A body that
  never took the gate or never reached the stand point fails on `(stand)`. The Stranger row also checks that after
  `notAtStand` he gives the gate up: he is let go for 35 s, past every actor's 30 s backoff of the gate, and exactly
  one `action=approach, result=gaveUp` line follows, with no second `action=approach ... result=ok` line.
- `SubSystemsLeverGateStrangerPursuit`, `SubSystemsLeverGateStrangerBattery` and
  `SubSystemsLeverGateStrangerInterrupted`: the SubSystems scene with the Stranger, running his real AI interval
  (`BundyAIBase.DoAIInterval`) instead of the copied pursuit. In `Pursuit` a live hunt target stands past the gate
  and his goal is where he believes the target is. In `Battery` his battery route runs through the gate, with a
  stand-in battery coordinator, and the route leaves his destination to the switch task. In `Interrupted` an action
  takes his body mid-approach: the task ends `interrupted`, the claim is free, there is no backoff and his stop
  distance is restored.
- `SubSystemsLeverGateStrangerLeafChanged` and `SubSystemsLeverGateStrangerFinisherWindow`: the `Pursuit` world, with
  finisher readiness pinned off (no finisher pack loads in the editor). In `LeafChanged`, the frame his hold has run
  its length a player pulls the lever (the trigger's bool and its animator's bool, as the replicated update leaves
  them on the host) and pulls it back a second later. In `FinisherWindow`, 0.5 s into his hold a landed hit opens the
  forced-critical-finisher window on the target and his body is warped 3 m back along the hallway and held there
  until the task ends. He is then watched for 45 s. Both pass on one `action=operate ... result=leafChanged` (or
  `result=finisherWindow`, with no `notAtStand` line), no `result=gaveUp` line and the gate not in his give-up set,
  the gate backed off for every actor right after the end, a second `action=approach ... result=ok` line no sooner
  than the 30 s backoff after the end, the leaf trigger silent and no `exception` line from him.
- `SubSystemsLeverGateFarSide` and `SubSystemsLeverGateFarSideStranger`: the SubSystems scene with the frame turned
  round: the soldier or the Stranger starts on the side with no lever (prefab x = +6) with its goal on the lever's
  side (x = -4), the route COMPLETE through the shut leaves. The lever's stand point lies through the gate's
  non-carving obstacle, so the switch path refuses the gate. For 20 s: at least one
  `action=approach, result=controlUnreachable` line from the actor (`[UAT][Door]` or `[Bundy] Switch gate:`) and
  no `action=approach, result=ok` line, every trigger of the prefab at rpcs=0 and nonPlayerCalls=0, the leaves
  still (under 0.05 m), the body never past the leaves' plane, and `Interact` and the player's `TriggerAnimation` 0.

On base `5329ede2` (no control-driven gates) the three crossing rows fail with their own `(a)`/`(b)`/
`(d)`/`(e)` clauses and `NotOurs` passes; `WesleyVaultChamberLeftAlone` came with R8 and was not run there.
The mutation batch's baseline at `53d90eb9` passed all 13 rows of the group as it stood then.
Host/client and late-join agreement remain LIVE gates: the RPCs need a NetworkManager this fixture does not
have.

## The Stranger's door saw (#1901, `DoorSawChecks.cs`, `-Check DoorSaw`)

`-Check DoorSaw` runs `BlacksiteModdedDoorChecks.RunDoorSaw` (a focused group, not in All) on the ModdedDoors
harness and prints one `DoorSaw.<Row>: PASS|FAIL|UNRESOLVED ...` line per row, after that row's `DoorSaw.<Row> [Bundy]`
lines, then `PASS DoorSaw: 19 rows ...`; any FAIL or UNRESOLVED row fails the group. Every row but `RealPrefabSurvey` runs the production
Stranger (`BundyAIChainsaw` with his `BundyDoorOpener`, his real `DoAIInterval` every `AIIntervalTime`, his opener's
`Update` every 60 Hz frame) hunting the round's only player through a locked door that closes his only route, on a
30 m floor with one wall and its aperture.

The steel door is `BlacksitePathGateChecks.BuildLockedDoor` at the shipped leaf's size (1.51 x 3.10 x 0.20 m, its
obstacle 1.06 x 3.40 x 2.22 m), the lock object half a leaf in from the animated `DoorMesh` so its origin is the hinge
edge, a renderer box on the leaf, a radar icon under it as the shipped `Plane` (a MapRadar-layer strip by the sill,
2.41 m across with 0.90 m past the hinge edge, so a leaf box that counted it would fail every hinge row) and an
editor-built controller whose `Door1Open` turns the leaf 99.9 deg about its
up axis in 0.417 s, with the shipped clip's curve types (Euler-angle curves on `DoorMesh` itself, a constant
`BoxCollider.m_Enabled` curve on the lock object). The sliding door's clip slides it 1.6 m instead; the double door
adds `doorTriggerB`. The bunker row loads the real `BunkerHeavyDoorMapModel` from `-GenericBunkerBundlePath` (its
triggers rebound from the UnityPy extraction RunNative runs for that root) and puts a `DoorLock` on its lock object.
What the fixture owns: the four steel-door hinge rows and the knockdown and rig capture rows put Bundy's shipped
controller (the `BundyChainsaw` prefab's, from `-bundyBundle`) on an Animator under the Stranger as his
`creatureAnimator` (no avatar, root motion or animation events), the other rows none; his door saw's length is his own
clip table either way, the attack index is read off `PlayAttack`, his blade's contact off `SetSawContactServer` and
`EndSawContact`, and what a copy hits off its `OnCollisionEnter`; his engine
loop is held ready until the saw starts; `BundyDoorBreakaway.Send` is counted and not sent; his door-sound ClientRpc
is delivered to his own `PlayBundyAudioLocal` with stand-in clips in the three door pools, his body counting as
spawned inside `PlayDoorSound` alone, and a stand-in clip is recorded (time, emitter) at `AudioSource.PlayOneShot`
instead of played; his emitters get the disabled `FixtureOccludeAudio` (the headless editor cannot add the game's);
`RoundManager.PlayAudibleNoise` is counted and skipped; `AnimatedObjectTrigger.PlayAudio` (the vanilla open's sound) is
counted per trigger, and `Animator.SetTrigger(string)` per animator and name; `DoorLock` and `OccludeAudio` lifecycles do
not run; the controller also has a trigger `Kick` no transition reads. Layer 12 (the loose copy's) meets for the group
exactly the layers the game's collision-matrix row gives it (0, 1, 2, 4, 5, 7, 8, 9, 11, 12, 20, 31), so only the
copy's own exclusions keep it off InteractableObject (9) and PlayerRagdoll (20). A fixture prefix on
`BundyDoorLeafCopy.Init`, the copy build's last step, throws for the one client door the peers row names; no input
the game can give makes that build throw.

- `HingeSawPushFaceHingesRight`, `HingeSawPushFaceHingesLeft`, `HingeSawPullFace`, `HingeSawRootTurned` (root yawed
  90 deg), on Bundy's controller: (choice) `hinge saw (hinges on his <side>, <push|pull> face)`; (attack) index 4
  once, never 3; (start) he starts within 0.05 m and 2 deg of the stand point (1.90 m off the leaf, 0.15 m in from the
  hinge line), his approach ending within 0.15 m of it; (kick) one `Released` send 4.20 s (+1 frame) after the start;
  (state) his Animator's current or next state on a layer is `Atk_DoorSaw_HingeJam` within two frames of the start and
  on every frame to the kick; (blade) his blade's contact starts 0.50 s and leaves the hinges 3.67 s after the start,
  one frame each (the first `SetSawContactServer` that makes it the opener's, the first `EndSawContact` of it with
  `the blade left the hinges`); (unlock) one vanilla unlock; (open) the door marked open as an enemy opens it, the leaf
  trigger's bool set, the vanilla open never played; (parts) every renderer and collider under the leaf off, the
  triggers not interactable, the obstacle and the leaf's Animator off, every GameObject as active as before; (copy)
  one copy, with no MapRadar-layer renderer on it; (rest) one `Rested` send within
  8 s of the kick, the copy frozen at that pose, its centre 1 m or more past the hinge line along the kick with every
  corner past the wall, lying (centre 0.5 m or less above the floor); (route) the doorway path complete; (sound) one
  DoorKick and one DoorBreakaway at the kick from within 0.15 m of the contact point, one DoorLand on the copy at its
  first hard impact, each with its `[Bundy] Door sound` line, and no audible noise; (bodies) with 2 m capsules on the
  player (3), interactable-object (9), enemy (19) and ragdoll (20) layers, free bodies with no gravity, standing past
  the leaf's centre along the kick 1.3 m, 1.9 m (0.65 m toward the latch edge), 2.5 m and 1.9 m (0.65 m toward the
  hinge), the copy hits at least one collider, none on those layers, and no body moves
  (0.001 m, 0.1 deg); (complete) the run's end line; (interval) no exception. The first row then tries the door from
  1 m off the leaf's centre on his side, each try followed by the door open and unlocked, the leaf parts and the
  obstacle off, its one copy and no vanilla toggle: (interact) the player's interact ray (mask 1073742656, 5 m) meets
  no `InteractTrigger` and no door trigger is interactable; (key) the key's ray (mask 2816, 3 m, hitting triggers)
  resolves no `DoorLock` as `KeyItem` resolves it, then vanilla `UnlockDoorSyncWithServer` runs; (lockpick) the same
  ray, then vanilla `TryPickingLock` runs; (meter) no enabled collider of the door overlaps a 0.5 m sphere in the
  doorway, so the enemy door meter's `OnTriggerStay` never reaches it (that lifecycle does not run here, and vanilla's
  body returns without a NetworkManager). It then re-locks the door with vanilla `LockDoor` and watches 30 s:
  (steady) the path stays complete, the same copy at its rest pose, the leaf parts unchanged, no new saw start, send
  or unlock.
- `HingeSawWideLeaf`: the first row's door 3.6 m across, so its lock lies more than the landing's 1.5 m lookup from the
  kick point (1.65 m; a fixture that misses that fails the row before the run): the first row's clauses up to
  (complete), less (state), (blade) and (bodies), with (sound) proving the DoorLand plays on this door's copy.
- `HingeSawPeersAndRoundReset`: the first row's clauses up to (complete), less (state), (blade) and (bodies) (no
  Animator, no bodies), then the same door built where the host's stands, locked there first as a late joiner's seed
  locks it: (host) the host's copy at its `Rested` pose; (peer) `ApplyReleased` launches a copy with the leaf off and
  the lock clear, and `ApplyRested` blends it onto the host's pose (0.001 m, 0.1 deg) and freezes it; (repeat) both
  again change nothing; (late) a door given `Rested` only places its copy there at once, the lock clear. The client
  doors that follow are haunted, get `Released` then `Rested`, and all but the last have their leaf's renderers off, so the client
  finds no leaf: (fallback) at a door whose trigger is not a bool (`Kick`), locked there or not, the animator's trigger
  fires once, the triggers go off, lock and haunt clear, with no open sound, no `UpdateAnimTriggerServerRpc` or
  `UpdateAnimServerRpc`, no vanilla `TriggerAnimationNonPlayer` and no copy; (open) a shut bool door, locked there, opens
  the same way with its bool and its animator's `Open` set, and one already open stays open; (usable) a door whose
  trigger has no animator keeps its triggers usable and unlocked, with no failure line; (failure) a door whose copy build
  throws (the fixture prefix) loses that copy one frame later, root and all (the copies' container and the copy count
  as before), is marked failed, logs `Door breakaway on 'FailCube' (client) failed: ` once, takes the same fallback with
  its leaf intact, and starts no other build on a later `Rested` or a replay of both; (lock) no client path calls
  `UnlockDoorSyncWithServer`; (reset) `OnSetShipReadyToLand` clears all three copies and every
  release (`Door leaf copies cleared: 3 (SetShipReadyToLand)`); (hooks) the four round hooks patch
  `StartOfRound.SetShipReadyToLand`, `ShipLeave`, `EndOfGameClientRpc` and `GameNetworkManager.Disconnect`, and each
  clears a copy alone.
- `SwingSawDoubleDoor`, `SwingSawSlidingDoor`, `SwingSawPartMissing` (the cached obstacle gone until the choice),
  `SwingSawNarrowDoorway` (a wall 0.6 m beside the stand point) and `SwingSawNoFlightRoom` (a wall 1.0 m past the
  leaf): (choice) `swing saw (LeafNotHinged: SecondLeaf|LeafNotHinged: Slides|PartsMissing|NoBodyRoom|NoFlightRoom)`,
  the reason alone or followed by `: ` and the numbers production measured;
  (attack) index 3, never 4; (complete); (unlock) one vanilla unlock; (open) the vanilla open played once; (kept)
  nothing sent, no copy, the leaf intact; (sound) no door sound.
- `HingeSawBunkerHeavyDoor`: the first row's clauses up to (complete), less (state), (blade) and (bodies), on the real
  prefab (the choice line read up to his side), and
  (bunker) its leaf's mesh colliders, the inactive `Bars` among them, all off. When it fails it also logs four
  `[leaf]` lines taken before the run: the leaf's animator, controller and each clip's length, legacy, empty,
  looping, wrap and root-curve flags, with the leaf's local Euler angles then and at production's measure; then
  each clip's start-to-end change of `DoorMesh` and its direct children, sampled (a) on an empty-GameObject rig
  with `SampleAnimation`, (b) on a clone of `DoorMesh` with its Animator off, (c) on an empty rig with its own
  Animator through a `PlayableGraph` (a looping clip also just before its end).
- `HingeSawStunBeforeKick`, `HingeSawDeathBeforeKick`, `HingeSawKnockdownBeforeKick` and
  `HingeSawRigCaptureBeforeKick`, 2 s into the saw (`BeginStaggerInternal` with the stun hold, `isEnemyDead`,
  `BeginStaggerInternal` with the large stagger as the forced knockdown starts it, or `BeginPestControlCapture`; the
  last two on Bundy's controller): (end) `ended after 2.00s: <cause>; the door stays locked, retry from R` with the
  cause `interrupted by stun hold`, `death`, `interrupted by knockdown` or `interrupted by rig capture` and R 5.5 s
  after the end; (door) locked, shut, never unlocked; (kept) nothing sent, no copy, the leaf, its obstacle (carving)
  and its Animator intact.
- `HingeSawStunAfterKick`, 0.1 s after the kick: (complete) the run completes with no early end; (kick), (unlock),
  (open), (parts) and (copy) one copy: nothing undoes a release.
- `HingeSawBatteryRoute`: a stand-in battery coordinator sending him past the door, and the player, hunted past it,
  sheltering in the shut ship as his saw approach begins: (route) the battery route took his intervals; (approach) it
  wrote his destination 0 times over the intervals that began in his saw approach; (choice), (attack) and (start) as
  the first row.

Host/client agreement over a real NetworkManager, the clip's look and the sounds' mix remain LIVE gates. So does a
new messaging manager clearing every copy (`BundyDoorBreakaway.Tick`): it reads a listening `NetworkManager.Singleton`
and its `CustomMessagingManager`, which NGO creates only when a session starts over a transport, and this harness starts
none.

### DoorSaw.RealPrefabSurvey

`RealPrefabSurvey` (`DoorSawSurveyChecks.cs`) runs no Stranger and builds no route. It instantiates each door prefab below
alone from its installed bundle, rebinds its triggers from the UnityPy extraction as the bunker row does, and puts a
`DoorLock` on every lock object the extraction's `doorlock` records name, with the bundle's own `doorTrigger`,
`doorTriggerB`, `twinDoor` and `canBeLocked` (an empty `doorTrigger` and the cached obstacle as `DoorLock.Awake` sets
them). Every animator of the prefab then plays its default state past its longest clip, so the leaf is closed and idle as
a spawned door's is (Eternal Void's `2SteelDoorMapModel 2` `Door1Close` ends off the prefab's own pose). Production
measures each `DoorLock` (`BundyDoorLeaf.Measure`), runs the shape test (`BundyDoorSawRules.ClassifyLeaf`) and the parts
check (`BundyDoorLeaf.PartsFound`), and `BundyDoorSawRules.Choose` names the saw; his stand point on the NavMesh and the
room for his body and for the leaf's flight depend on the level, not the prefab, and count as met. One line per `DoorLock`:

`DoorSaw.RealPrefabSurvey [door] <mod> <bundle> <prefab>[/<lock object path>]: hinge saw|swing saw (<reason>) [<measured>]`

The reason is production's choice-line text (`Hinged`, `PartsMissing`, or `LeafNotHinged: <verdict>` with the numbers
`LeafVerdictText` gives); the bracket is what production measured (door fields set or missing, clips, open poses, moving
roots, the mover's turn, hinge tilt and slide, the leaf's pivot against its width faces, the parts), and at a hinge saw
his kick point's distances across the floor (`kick point <a> m from the lock, <b> m from the leaf box's centre, <c> m
from the leaf box`; the kick point is production's hinge-plan contact point, the box `BundyDoorLeaf.LeafBox`, the one
the copy spawns from and the landing sound's lookup clamps to), followed by
`, expected <saw>` when the saw differs. The row passes when all 17 `DoorLock`s on the 16 prefabs get the expected saw,
and its line names the widest hinged leaf with the same three distances. A
different saw, `DoorLock` count or a production throw fails it; otherwise a missing bundle, root or extraction makes that
prefab's line `UNRESOLVED (<why>)` and the row UNRESOLVED. RunNative passes every survey bundle and extracts the roots of
those present in a second UnityPy run appended to the trigger extraction, so a missing survey bundle never touches the
bunker row. Each bundle the row loads is unloaded after its prefabs.

| Mod, bundle (RunNative parameter, default profile) | Prefab | Expected |
|---|---|---|
| Generic Interiors, `generic interiors bunker.lethalbundle` (`-GenericBunkerBundlePath`, Test 3) | `BunkerHeavyDoorMapModel` | hinge saw |
| Generic Interiors, `generic interiors dr and ss.lethalbundle` (`-GenericDrSsBundlePath`, Test 3) | `Loungedoor` | hinge saw |
| Generic Interiors, `generic interiors sh and br.lethalbundle` (`-GenericShBrBundlePath`, Test 3) | `Liminaldoor`, `SHBreakroomdoor` | hinge saw |
| Liminal House, `liminalhouse.lethalbundle` (`-LiminalHouseBundlePath`, Test 3) | `HouseDoorNorm`, `HouseDoorGlass`, `HouseDoorGlassPool` | hinge saw |
| Liminal House, `liminalhouse.lethalbundle` | `DoubleDoorOutsideNormalHouse` | swing saw: its `doorTriggerB` is set (`SecondLeaf`) |
| Eternal Void, `lostedificeflow.lethalbundle` (`-EternalVoidBundlePath`, Test 3) | `YellowMineDoor`, `2SteelDoorMapModel 2` | hinge saw |
| Wesley's Interiors, `dreadlab.lethalbundle` (`-WesleyDreadLabBundlePath`, Pilot; Test 3 keeps it disabled) | `SteelDoorMapModelWide` (two `DoorLock`s, the second leaf mirrored), `JanitorDoorMapModel` | hinge saw |
| Wesley's Interiors, `carnivalinterior.lethalbundle` (`-WesleyCarnivalBundlePath`, Pilot) | `WoodFunhouseDoorSmall` | hinge saw |
| Wesley's Interiors, `carnivalinterior.lethalbundle` | `WoodFunhouseDoorFall` | swing saw: its open, fall and fist clips end in different poses, the fall about a horizontal axis |
| Wesley's Interiors, `grandarmoryinterior.lethalbundle` (`-WesleyGrandArmoryBundlePath`, Pilot) | `ShippingContainerDoor` | swing saw: its lock object has only a trigger collider, and two leaves move |
| Wesley's Interiors, `grandarmoryinterior.lethalbundle` | `NotYellowMineDoor` | hinge saw |

The seven vanilla door prefabs live in the game's `sharedassets1.assets`, which this editor cannot load; each is covered
by a modded prefab of its structure: `SteelDoorMapModel` by Generic Interiors' `Loungedoor` (the same hierarchy,
components and clips); `FancyDoorMapModel`, `FancyDoorMapModelDarkWoodFrame` and `FancyDoorMapModelGlass` by Liminal
House's `HouseDoorNorm` and `HouseDoorGlass` (the same leaf, lock object and `Door1Open`; the three differ from each other
only in their renderers); `YellowMineDoor` by Eternal Void's `YellowMineDoor` (byte-identical); `GlassDoubleDoorsMapModel`
by Liminal House's `DoubleDoorOutsideNormalHouse` (a copy); and `BathroomShowerDoor` (a slider whose `canBeLocked` is 0)
by the synthetic `SwingSawSlidingDoor` row.

## A locked door on the only route (#1788 W4-S2, `LockedRouteChecks.cs`, `-Check LockedRoute`)

`-Check LockedRoute` runs two rows on real 60 Hz frames, with four production members (navigator,
coordinator and door hand driven through `TickMaintenance`, every destination through
`SetDestinationThrottled`) and the production room-route planner built through
`BlacksiteSquadRoutePlanner.FromSynthetic`. The squad tick is the fixture's: it repeats
`TickSquadRoute`'s order (`Observe`, `TryPlan`, the lead's held `LeadWaypoint`) each frame, and
followers follow the lead. The file header lists what else is fixture-owned.

- **LR1** (fails on base): entrance tile A's only exit is a vanilla-sized `SteelDoorMapModel` locked
  door 4 m off A's centre line, so the carved A->B walk ends more than 2.5 m from the door (printed
  before stepping). Within 10 s the hand prints `[UAT][Door] ... locked=True, action=unlock, result=ok`.
  The door ends unlocked and open, the committed route holds B, and all four members cross the A/B
  wall within 30 s. Prints `PASS LR1 locked only route: ...`; a failure runs at least 20 s and throws
  `LR1: <why>; noRoute=<n>, doorLines=<n>, members=..., route=...`.
- **LR2** (passes on base and on the fix): A has a locked door straight into objective tile C and an
  open way round through B. All four members reach C within 40 s, the door stays locked and no
  `[UAT][Door]` line names it. Prints `PASS LR2 off-route lock left alone: ...`.

Each row clears `BlacksiteDoorInteraction`'s per-round door cache by reflection, because the
fixture's round key never changes between rows. It also writes its `[UAT][Route]`, `[UAT][Door]`
and `[UAT][Interaction]` lines (the last 80) to the Unity log under a `[LockedRoute]` prefix.
Both rows always run; an LR1 failure is thrown after LR2 has run. The native `All` run also runs both
rows, as its last group.

## A slime in the hazard read (#874 S7.4, #1305 H)

`RunNative.ps1` includes `HazardMemoryChecks.cs`, which runs after `MonsterReciprocityChecks` and
prints `PASS hazard memory (#874 S7.4, #1293 R1)`. It builds a real `BlobAI` body the way that check does -
`SlimeBones`, `SlimeRaycastTargets`, `centerPoint` and `serverPosition`, so
`BlacksiteHazardFootprint.Near` measures a genuine ray rather than a root distance - registers it in
`RoundManager.Instance.SpawnedEnemies`, and puts a soldier stub on a live `NavMeshAgent` on its own
baked strip. The fixture owns the walk and the clock of the squad's perception pass: every
`VisualTickSeconds` it runs the pass's hazard half - `BlacksiteHazardAwareness.PublishRows` into a
fixture-owned table, then the member's `ObserveHazardRowsServer`. `BlacksiteDiagnostics.Enabled`/`Log`
are patched so the emitted lines are asserted directly.

Since #1305 H a dangerous slime is a live hazard disc, a constraint on routes, with no warning band,
no hold and no escape record. The file branches on the DLL it runs against. On a build that still
has `TickHazardAvoidance` it runs the S7.4 acceptance F at 30, 60 and 120 Hz (a member closing at
4.5 m/s from 12 m holds an escape outside `Near(blob, point, 0.35)` at 6 m or more with 1.5 s of
travel margin). On the current build there is no band to measure, so F does not run; how members
walk round a slime is proven by `HazardFootprintChecks` (`COIL_DOES_NOT_SHADOW_SLIME`,
`BLOB_CORRIDOR_ONE_REVERSAL`) and `MonsterReciprocityChecks`. The walking-stage predicate runs on
both: with a committed `Entrance` task in `Approach` and `Align`, `BlacksiteInteractionCoordinator`
`TraversalForbidsStop` is false and the member's hazard read runs - on the current build a member
standing in the slime asks its own motion owner for exactly one way out (a captured `Request`); in
`Perform` and `Confirm` - the teleport frame - it is true and the read raises nothing.

## Hazard discs constrain the route (#1283 S5, #1305 H)

`RunNative.ps1` includes `HazardFootprintChecks.cs`, which runs last in the `Combat` group and is
the whole of `-Check Hazard` (`PASS focused Hazard`), so a base or candidate DLL is judged on these
rows without the Combat group's prefab rows. It prints
`PASS hazard footprints (#1283 S5, #1305 H): HIVE_CORRIDOR_PASSES, HIVE_PATH_THROUGH_DETOURS,
COIL_WATCHED_NO_TOUCH, COIL_DOES_NOT_SHADOW_SLIME, NEST_RING_LEAVES, INSIDE_LEAVES_DIRECTLY,
HIVE_PICKED_UP_RESUMES, COIL_WATCHED_PLAYER_COMBAT, BLOB_CORRIDOR_ONE_REVERSAL,
HAZARD_OWNER_NO_FLIPFLOP (a) and (b), COIL_ONE_WATCHER_DIVIDE`. Every row runs, each failure also
prints `ROW FAIL <row>`, and the group
throws all of them together at the end. Real frames at 60 Hz, real `NavMeshAgent` members with a
bound navigator on a baked floor. The swarm (`FixtureBees` tending a placed `FixtureCargo` hive),
the Coil-Head (`FixtureCoil` with its own `NavMeshAgent`), the slime (HazardMemoryChecks'
`FixtureBlob` body) and the sapsucker (`FixtureKiwi` with a nest and a `FixtureKiwiEgg`) run none of
their own entry points. Disc questions go through `BlacksiteHazardAwareness.OwnDisc`; `Nearby`'s
acceptance is `null` for a node filter.

The first seven rows (the narrow rows) own a `BlacksiteWorldModel` (`TryGetWorld` answers it) and
run the pass's hazard half (`PublishRows` + `ObserveHazardRowsServer`, with the exit and escape
events it raises) every `VisualTickSeconds`. The navigator's `TickMaintenance` and
`SetDestinationThrottled` - the motion owner's route admission - walk the member, and on every
frame its goal is re-issued through `SetDestinationThrottled`, which stands in for the duty board.
The last four rows (the brain rows) run the director's own pass
(`BlacksiteSquadDirector.UpdatePerceptionServer`, a squad director with no mission and
`_missionReleased`) and, for each stepped member, the statements of `BlacksiteSoldierAI.Update` a
living interior rifleman reaches, in Update's order, through `Brain.Frame`: the decision,
`ExecuteSquadOrder`, combat acquisition from the squad table, every fire gate but the animator's,
and the shot against the player's real collider. Their player's sight is the fixture's, and he hits
a member through the production `HitEnemy`. Deleted members (`TickHazardAvoidance`, `ProbeRadius`,
`WarningRadius`) are reached by reflection with null checks, and behaviour kinds are compared as
names, so the same file compiles and runs against a pre-#1305 DLL, where the rewritten contract rows
and the three new rows fail on their own assertions.

- `HIVE_CORRIDOR_PASSES`: R3's geometry, the hive 3.9 m off the midpoint of a 30 m corridor. Premise:
  the route passes 3.5-4.3 m from the hive, and there the run-speed probe proposes the swarm. The
  member reaches its goal with no `[UAT][Hazard]` line naming the swarm; the swarm's footprint is one
  live `Hive` disc of `HiveFootprintRadius` (3 m).
- `HIVE_PATH_THROUGH_DETOURS`: the hive 0.5 m off the same line, so the route crosses the disc. The
  member never comes inside the disc (3.0 m less 0.1 m), its agent path never crosses the live disc,
  it reaches its goal, and it says so in transitions only: at least one `action=detour` line naming
  `kind=Hive`, at most three lines, no `hold at edge`.
- `COIL_WATCHED_NO_TOUCH`: a Coil-Head on a walker's straight route, natively frozen by a registered
  squadmate 10 m aside who faces it with a clear line (the coil's own Update does not run, so its
  stop/go line is entered every frame as `stoppingMovement = AddSoldierObservers(false, coil)`). The
  walker never comes inside `CoilFootprintRadius` (2.5 m), its path never crosses the disc, it
  detours to its goal, it never moves the Coil-Head more than 0.1 m, and the squadmate still freezes
  it; `IsHazard` stays false for it. While frozen, `OwnDisc` is a live
  `Coil` disc and the squad pass publishes the Coil-Head's Hazard row, and `Nearby` without an
  acceptance (the node filters) does not answer for it. #1293 R5: the disc and the row are the native
  verdict's - with the squadmate turned away the coil moves and the pass drops the row; frozen by a
  gaze the squad does not own the disc is live and the row comes back; moving while he faces it there
  is neither; his gaze freezing it again brings the row back.
- `COIL_DOES_NOT_SHADOW_SLIME`: a frozen Coil-Head off the member's route, spawned before a
  Dangerous slime on it, so the pass publishes the Coil-Head's row first. A goal through the slime is
  admitted against the slime: a `detour` or `blocked` line naming `kind=Slime`, no line naming the
  Coil-Head, and no path into the slime.
- `NEST_RING_LEAVES`: a cold sapsucker's nest ring (`protectNestRadius` 7) with an egg 0.5 m off its
  centre; a member 6 m from the nest on the egg's side, inside the nest disc and outside the egg disc,
  with no goal. It leaves the nest ring directly (its distance to the nest never shrinks) and never
  enters the egg disc: the egg whose centre is nearer does not hide the nest.
- `INSIDE_LEAVES_DIRECTLY`: a member 1.5 m from a placed hive (inside the 3 m disc) with a duty goal
  15 m straight away. It walks out of the disc directly, never back toward the hive, prints no
  `blocked` or edge-hold line, and reaches its goal.
- `HIVE_PICKED_UP_RESUMES`: a hive in a 3 m corridor, so its disc closes the corridor and there is no
  detour. The member is Blocked (exactly one `action=blocked` line naming `kind=Hive`) and waits
  outside the disc with no path through it. A player takes the hive without moving it - (a)
  `isHeld = true`, (b) `isPocketed = true` with `isHeld` false - and within 1 s there is an
  `action=clear` line and the member moves; it walks on past where the hive stood with no further
  `blocked` or `detour` line. The flags are restored in a `finally`.
- `COIL_WATCHED_PLAYER_COMBAT` (pass-8 run 2): a rifle member's escort route runs through a Coil-Head a
  watcher that is never stepped keeps natively frozen. At 7 m from it (or after 8 s) a player
  appears 5 m away on the side away from the Coil-Head, the rifle sees him, and he hits the rifle
  twice through `HitEnemy`. `SelectedBehaviour` becomes `Combat` within 0.5 s with nothing in between
  and stays Combat while the player is there; at least one `[UAT][Shot]` fires, every shot from
  outside the 2.5 m disc; no frame has the member inside the live disc or its agent path across it.
  With the player no longer controlled the member passes the Coil-Head within 12 s, the Coil-Head
  never moves more than 0.1 m, and the watcher still freezes it.
- `BLOB_CORRIDOR_ONE_REVERSAL` (pass-8 live acceptance 5): a member walks its `SearchLastKnown` sweep
  route down a 3 m baked corridor with the dangerous slime 40 m away. Once it has advanced 3 m (it
  must within 8 s) the slime crosses into the corridor ahead of it, its ray across the whole width.
  Over 20 s the member advances more than 0 m before the encounter (measured and printed). It turns
  back along the corridor at most once (0.5 m dead-band), never stands inside the slime, and its
  owner stays its job (`SquadOrder`) while it waits.
- `HAZARD_OWNER_NO_FLIPFLOP` (run 2's member 5): a `SearchLastKnown` duty route through a frozen
  Coil-Head whose watcher looks away for 0.3 s every 2 s. The member's `SelectedBehaviour` never
  goes A -> B -> A within 1 s.
- `COIL_ONE_WATCHER_DIVIDE` (#1305 E4, the Divide playtest, log l.18817-18853): a Coil-Head at the
  log's disc centre, escort member 0 10.7 m from it on an `EscortCarrier` job whose goal leads away
  from it (facing it, so his gaze freezes it and the squad knows it) and idle member 3 4.6 m from it
  with no order and his back to it along a clear line; both are stepped and registered gaze
  observers. Over 1.5 s member 3 `IsWatchingMonster` and ends within 10 degrees of facing it, member
  0 never watches, stays `SquadOrder` and walks at least 0.5 m toward his goal, and exactly one of the
  two watches on every frame after the first watch. Member 3 then dies (`isEnemyDead`, deactivated,
  no longer stepped) and within 0.5 s member 0 watches and keeps the watch. It reads only
  `IsWatchingMonster`, transforms and the brain's selection, so it runs red on a DLL without the
  election (member 0 watches, member 3 never does).

Live play decides the rest: the squad entering past R3's hive, a watched Coil-Head in a real
corridor with a player shooting, a slime in a real corridor, and a nest on a real moon.

## Rifle target sharing and stale suppression (#874 S10.3)

`RunNative.ps1` includes `RifleTargetChecks.cs`, which runs inside `HandoffChecks.cs` beside the
other combat-controller checks and prints `PASS rifle target sharing (#874 S10.3)`. It builds the
real `BlacksiteCombatController` on four real `BlacksiteSoldierAI` members and a real
`BlacksiteSquadDirector`, and drives the real `BeginSuppressionFire`, `FireShotEvent`,
`EngageSelectedTarget` and the rifle's own `TryFindCombatTarget` over the director's real squad
table (#1293 R1), whose rows are written through the table's own `Saw`/`Heard`/`Told` the way the
perception pass and the radio write them. Server identity, the member's director (the members are
not spawned, so `TryGetSquadDirector` is handed the fixture's director), the firing lane, aim
alignment, player eligibility, voice, the fire animation, the combat hold and the replicated weapon
and baton writes are the fixture boundaries. Unity cannot advance `Time.time` inside one synchronous
call, so a sighting is written with the time it happened.

It asserts that a point last seen 1.20 s ago schedules no burst and reports the readiness
`SuppressionStale`, while the same point seen 0.50 s ago still suppresses, so the gate is a
staleness test and not a refusal to suppress; that a shot the muzzle re-check cancels for sight
defers the next attempt by `SuppressionCancelDeferSeconds` 1.5 s and says so with `deferred=1.5`
appended to its `[UAT][Shot]` line; that a rifle 8 m from the reporter, with its own eyes off the
player, takes the squadmate's `Saw` row as its target through its own `TryFindCombatTarget` and
reports something other than `NoTarget`, and still cannot fire, because `FireShotEvent` cancels on
the firing lane; that a `Told` or a `Heard` row of the player is never a target, which is the #314
locality rule and S7.5; and that a baton member's `[UAT][CombatDecision]` `unseen=` is its own eyes'
`MemberSawAt` on the engaged row - `Infinity` while only the reporter's eyes ever had the contact,
`0.50` for its own sighting 0.5 s ago - rather than the time since it spawned.
A stranded member (`STRANDED_SURVIVOR_FIGHTS`, #1293 R1) with `_transportLost` set and no director
answering `TryGetSquadDirector` still takes his own `Saw` row of a player 8 m out as his target and
reads `IsAware`, and his controller holds the engaged row in `InOwnSight` with a readiness other than
`LostSight` or `NoTarget`; after `ReleaseMission` he keeps his slot and the squad's table, and
`UpdatePerceptionServer` still runs although the fixture mission is not a server.
`SuppressionStaleSeconds` 1.0, `SuppressionCancelDeferSeconds` 1.5, `SuppressionRetrySeconds` 0.25
and `MaximumShotRange` 16 are pinned in the same file; the decay is `CombatArbitrationChecks`'
`ONE_DECAY` row.

On unchanged code the first case reproduces the 2026-09-09 wall shot and fails with
`a point unseen for 1.20 s must not be suppressed: state=Ready, fireAnimations=1, shots=1,
unseen=1.20, limit=NaN`.

## Contact bark, squad-wide re-decision and the adapter acquire (#874 S7.1, S7.5; #1293 R1)

`RunNative.ps1` includes `AlertPropagationChecks.cs`, which runs last inside `HandoffChecks.cs`
and prints `PASS alert propagation (#874 S7.1, S7.5; #1293 R1 one squad table)`. Nothing is
propagated any more: the squad has one world model (`BlacksiteSquadDirector.World`) and every
member reads the same row. It builds a real `BlacksiteRetrievalMissionController` and
`BlacksiteSquadDirector` on four real `BlacksiteSoldierAI` members at 0, 16, 18 and 25 m. Sight is
the fixture boundary: a member's sighting is the write the pass's eyes make (`World.Saw`, then the
member's own `NoteWorldChange`). `TryGetSquadDirector` answers with the fixture director, the
mission's `IsServer`/`IsInitialized` answer true only for the fixture mission and only while the
fixture runs a director pass (`IsServer` through its shipped setter: the auto-property getter is
inlined into `UpdatePerceptionServer`, which `RifleTargetChecks` compiles earlier in the same run,
so a getter prefix is never reached there), `RequestVoice` is counted, and server identity and the
replicated-variable writes are the other boundaries. `BlacksiteDiagnostics.Enabled`/`Log` are
patched, and the run prints SAMPLE echoes of the `[UAT][Contact] exact player visual` and
`[UAT][World] new|reacquired` lines it emits.

The check asserts that the first sighting of a player is `New`, requests one voice and arms the
per-class `ContactBarkCooldownSeconds` clock; that a reacquisition inside that cooldown is not
re-announced and does not re-arm it; that members at 16, 18 and 25 m are all `IsAware` from the one
row while only the eyes that saw the player hold its sight bit; and the same two bark rows on the
monster clock. A `New` or `Reacquired` row makes every living member's brain invalidate within one
director pass at any distance (`BlacksiteSoldierBrain.Invalidations` deltas 1,1,1,1, the pass's
`World.ChangeCount` re-decision), and a merely `Refreshed` row requests nothing of anybody.

For S7.5 the acquired soldier is turned to face away from a monster 7.9 m behind it, below both the
0.64 and 0.35 vision dot thresholds, its baton stowed, with an empty table. `NoteAdapterAcquireServer`
then writes a `Told` Monster row where the monster stands, so the squad (members 1 and 3) is aware;
nobody has the row in sight, `TryFindCombatTarget` returns nothing and no contact bark plays. The
soldier gets one more `BlacksiteSoldierBrain.Invalidations`, faces the monster through the ordinary
bounded facing request, and its baton is in `Drawing`. Driving `AcquirePassiveTargets` itself would
need the spawned-enemy list, an adapter and a physical line of effect, so the registry's call to the
hook is asserted against the compiled fixture assembly this suite already builds (a Cecil pin).

The class is HandoffChecks-only; it runs in isolation through a scratch copy's `NativeChecks` case.
Whether a live squad reaches the squad-wide re-decision against real frame timing is a gameplay
question this synchronous fixture cannot answer.

## Elevator boarding and the car's link (#874 S5.3, #1293 R4, #1305 G3)

`RunNative.ps1` includes `ElevatorBoardingChecks.cs` and `ElevatorLinkChecks.cs`, two files of one
class (`BlacksiteElevatorBoardingChecks`) on one cabin. The cabin is hand-authored: a 2.5 m square
clear interior with four walls, corner posts, a 1.4 m door gap on one face and its own floor slab,
all under a root named `AnimContainer` carrying a `FixtureElevator : MineshaftElevatorController`
component (the fixture actor `RunNative.ps1` generates). The lobby NavMesh is baked so it stops at
the door plane, which is the real condition: the agent path ends at the cabin lip and the last
stretch is hand-stepped. RC2 and RC3 are about our geometry rather than the vanilla mesh, so a
measured box reproduces them faithfully. The hand step is the production `BlacksitePhysicalStep.TryStep`
with the navigator's collision mask and `BlacksiteElevatorInteraction`'s own car-scope ignore
(`BeginCarStep`/`EndCarStep`/`CarStepIgnore`, composed with `BlacksitePhysicalStep.IgnoreSquadBodies`),
exactly as `WalkCabinThreshold` drives it. #1293 R4 made the round's car ONE link, and #1305 G3 made
it a group crossing: every member asking for that car waits at the near staging point, and when the
car stands open at his floor he takes the lowest free ride slot on the cabin floor
(`BlacksiteElevatorGeometry.RideSlot`, `Capacity` slots: four on this cabin) and steps in. The
`Elevator` lane in the mission broker is only the car's command lease: the one member who calls the
car or presses it away holds it (`event=reserved` ... `event=released`); riders need none. The target
floor is always the other floor, and nothing but the car is a clock: the car's own state is the
trip's progress, a call is made once per car state, and vanilla's 4 s call cooldown bounds a call
the car does not answer (`released ... reason=refused`). A member waiting for the car is the
navigator's generic `Queue`.

The geometry rows (`ElevatorBoardingChecks.cs`) own their clock; nothing in them reads `Time.deltaTime`.

- `PASS F5 pillar doorway line (#1056)` (was `PASS F5 pillar retry`) keeps the reproduction only: on
  a vanilla-sized footprint, production capsule steps from the F5 pose straight at the doorway
  waypoint are refused by `BottomRoomPillar2` on both mirrored sides at 30/60/120 FPS. The retry
  geometry it used to walk is deleted; the link row `PASS F5 link pillar` boards past the pillar on
  the production path.
- The ride point (the cabin's centre, a lone pusher's place and the no-geometry fallback): reachable
  from the doorway waypoint by a straight
  `ClearSegment` sweep with the elevator ignore OFF (the squad-body ignore only), inside the cabin,
  deeper than the doorway and on the car's floor at the landing. With the cabin floor collider
  disabled a step inside is refused by `TrySupportingGround` naming the missing ground: the ignore
  reaches the horizontal sweep only and can never walk a member into an empty shaft.
- #874 S9.1 (findings-elevator-traversal.md RC-E1) stretches only `elevatorBounds` to the vanilla
  mineshaft's proportions, 38 m under the car and 4.5 m over it (a 42.5 m column against the run's
  42.59 m), with the in-car marker lifted 0.35 m where the run logged it; only the shape is taken from
  the run. Through the production `NativeMineshaftAdapter`: `floorSource=insidePoint` with the lift
  removed by the downward probe, the shaft refused as a cabin, `MaxCabinHeightMetres` two
  `BlacksiteWorldLadderColumn.BodyColumnMetres`, `IsInside` refusing a point half a shaft under the
  car and one a body column and a half above the floor, `CabinFloorDisagreesWithLanding` reporting the
  metres it refuses on, and a rider boarding at 30/60/120 fps by the link's corridor-first rule:
  on its agent to the landing, then the hand step toward the geometry's stateless `BoardingTarget`
  (decided by the position alone) only within `LandingStandoff` of it.
  Before the repair the adapter placed the doorway 38.00 m under the landing (`floorSource=bounds`).

They close with `PASS elevator boarding (#874 S5.3, #1293 R4)`. The link rows
(`ElevatorLinkChecks.cs`) run on the same cabin with a second lobby baked 37 m down the shaft. Each
drives members through the production coordinator (`TryHandleDestination`, then
`TickActiveInteraction` and the navigator's `TickMaintenance` every frame) on real Unity frames with
`Time.captureDeltaTime` fixing the step, so every reported time is simulated seconds. Fixture
boundaries, all setup: the members' NetworkObject ids are written through the property setters and
answer `IsSpawned`, so the lane token (`OwnerToken`) is the `NetworkObjectId` the ledger and the stall
answer key on; one fixture mission answers `TryGetMission` and `IsServer`, so its blackboard broker
holds the car's lane and its director and planner are the ledger and the stall answer; diagnostics are
captured; and the vanilla car's `CallElevatorOnServer`/`PressElevatorButtonOnServer` are answered by
the fixture, which plays the car's travel the way vanilla takes a command (only while the car stands)
or, jammed, swallows it so the car stays parked. One fixture tick (`TickLink`) is one server frame,
also within one Unity frame: the coordinator advances a task at most once a frame
(`_lastInteractionTickFrame`, #1293 R3), so the tick clears that stamp first, and a
`TryHandleDestination` earlier on the same Unity frame stands for the frame before.

- `PASS F5 link staging (#1293 R4)` (was `PASS F5 runtime staging`): one claim on the near staging
  point across a bearing change; at the link start, with the car standing shut at his floor, the
  member commands it (`event=reserved`, no call: the car is already his, #1305 G3) and stays outside
  on his agent through 30 s with nothing released; with its doors open he steps in. #1262 P3: a clock
  is not an arrival.
- `PASS elevator link boarding (#1293 R4, #1305 G3)` (was the four-actor boarding at the 0.6 s
  headway): a lone member from 3 m behind the staging point, through the measured door normal and
  doorway waypoint onto ride slot 0 (the back row) at 30/60/120 fps, crossing the door face inside the
  1.4 m gap, with zero step refusals and the cabin floor under him.
- `PASS F5 link pillar (#1056, #1293 R4)` (new): the F5 pose and `BottomRoomPillar2` stand beside the
  link's cabin, each measured from its door face and side wall as from the vanilla cabin's, and
  production steps from the pose straight at the doorway waypoint are refused by the pillar here
  too. The link is corridor-first: the member, at the link start with the car open at his floor (no
  lease: `InLane` false), is issued the landing (`LandingOf`, held to the corridor by
  `ClampToLanding`) and walks there on his agent with `AgentSaved` false on every frame; his hand step
  starts within `LandingStandoff` (0.65 m) of the landing, and he boards onto ride slot 0 with zero
  step refusals on both sides at 30/60/120 fps.
  The lobby NavMesh is not carved by the pillar: the agent's walk is the NavMesh's, never a swept
  step. Mutant: in `TickHolder` the walk gate `HorizontalDistance(body, landing) > LandingStandoff`
  made `> BoardCommitDistance` fails it (`AgentSaved=True` on the first tick from the pose).
- `PASS elevator ride (#874 N5, #1293 R4 link)`: a 37 m ride at the run's 8.3 m/s (Vow seed 86393907,
  2026-09-23 round 2). The writer is the `Crossing` (#874 S4) through an outside door pause; the
  carried agent never gets a path and stays under the body wherever ground is within
  `BoardCommitDistance` and one step; on arrival the body steps off onto the target landing with the
  agent handed back; `event=boarded`, `event=arrived` and `event=released ... reason=arrived` are
  logged in that order. `OwnsOffMeshLink` claims a landing-to-cabin link authored on the car, an
  ownerless link ending in the car's column, a link whose reported owner is the car, an area-25 link
  and a link on a PathfindingLib `IElevator` (`FixtureSmartElevator`, which `RunNative.ps1` writes),
  and leaves a lobby link to the Jump motor; `BackOffLink` refuses a near side on the other floor and
  moves nothing (the run moved member 1 37.22 m). These rows do not drive `BeginLinkCrossing`: an
  agent enters a link only by walking a path onto it; the Witness group's link-custody rows do.
- `PASS elevator link long-frame ride (#1293 R4)` (new, X1): the 37 m ride up with five 0.2 s frames
  and down with five 0.25 s frames mid-shaft (1.66 m and 2.08 m of car travel each, enough to leave
  the body outside the `IsInside` band before the link's tick). After every ride tick the rider is in
  the cabin on the `Crossing` and moved by the cabin's full delta; the log has `boarded`, `arrived`
  and `released ... reason=arrived` in order; he steps off onto the target landing with the agent
  handed back, with no `event=handBack` and no step refusal. Mutant: the carry gated on `inside`
  alone fails it (`writer=Agent`, handed back mid-shaft).
- `PASS #874 S3 elevator ride is atomic (#1293 R4 link)`: at 40 % of the ride, at 30/60/120 fps, the
  extraction order (`Returning` and the withdrawal committed, so `IsRaidWithdrawing` reads true), the
  planner's Board request through `SetDestinationThrottled` and a production `SetEnemyStunned` leave
  the link committed and the body the ride's crossing; it lands, steps off and is released once,
  `reason=arrived`, with no `fallback` text and no interrupted task.
- `PASS elevator link refused boarding step (#1293 R4, #1305 G3)` (M3): clutter that is not the
  car's (Default layer, under no controller, so the car-step ignore leaves it in the sweep) stands
  across the cabin between the door and the back-row slots, with the car parked open and jammed at
  the member's floor. His hand step in is refused, and the refusal is the trip's exit event: the link
  ends once, `[UAT][Interaction] ... result=Failed, reason=stepRefused` (and `released ...
  reason=stepRefused` only if he held the command lease), with a `stepRefused` naming the clutter and
  him handed back off the car on his agent on the NavMesh. For 90 frames the same goal, asked every
  frame, is refused `missedGoal` with no new step, no new hand-back and no `[UAT][Monitor] stalled`;
  the car's doors closing ends the miss and the goal is taken again.
- `PASS elevator link survivor (#1293 R4)` (new, X2): the departed ship took the mission, so the
  fixture's `TryGetMission` answers nothing for this member (even ignoring transport loss) and his
  transport is lost: no broker, no lane, no ledger. On the bottom floor with a top-lobby goal (the
  main entrance stand-in) he takes the link lane-less: `event=reserved ... reason=noMission`, he
  calls the car down (`call:bottom`), boards, presses it up, arrives and steps off onto the top
  landing with the agent handed back, `released ... reason=arrived`; no `tripRefused` and no lane.
  It prints its `[UAT]` lines once each as `[Info   :MoonContracts.Blacksite] [UAT][<Area>] t=<time>
  <body>`, the shape the replay skills parse. Mutant: the `noBroker` refusal restored in
  `TryCreateNativeMineshaftTask` fails it (`tripRefused ... cause=noBroker`).
- `PASS elevator link survivor retries (#1293 R4)` (new, M1): the survivor reserves the car lane-less
  (`reason=noMission`) and calls it down; at 40 % of its travel, before his hand step, a production
  `SetEnemyStunned` ends the link through the coordinator's `Interrupt` (`released ... reason=interrupted`).
  An interrupt arms the same-goal refusal only for a member with a mission (#1293 R3: `miss: Broker != null`
  at both interrupt ends), so once the stun is over the same goal is taken again:
  `reserved ... reason=noMission`, `boarded`, `arrived`, `released ... reason=arrived`, stepping off onto
  the top landing with the agent handed back; no `tripRefused`. Mutant: `miss: true` at the interrupt
  ends fails it (`with no mission the interrupted link bars nothing and he takes the same goal again`).
- `PASS #1293 R3 SURVIVOR_LINK_RETRY` (new): a survivor with no mission heads from the top staging point
  for a bottom-floor goal while a crate on the cabin floor raises the floor the link measures above a
  step, so his link, which needed no command for a car open at his floor, ends at the landing with the
  coordinator's `result=Failed, reason=cabinFloor` and no `released` line. Every decision after his first
  answers an event production raised (`RequestDecision` captured, the next frame's decision asks the
  same goal again, events inside a decision dropped as the brain's own Tick drops them). The decision
  answering the failure is refused `missedGoal` and 120 frames pass with no event. The crate is taken
  out and the car's doors close: that change raises one `Outcome`, the decision answering it takes the
  link again and commands the shut car (`reserved ... reason=noMission`), and once the doors reopen he
  boards, rides down and steps off, `released ... reason=arrived`.
  Mutant: the `Broker == null ||` clause restored to the miss reset fails it (`the survivor's failed link
  refuses the same goal while the car is unchanged`: the decision takes the link and it fails again).
- `PASS #1293 R3 SURVIVOR_INTERRUPT_RETAKE` (new): a survivor with no mission, 3 m out from the bottom
  staging point with a top-floor goal, the car parked open and idle at his floor until he boards, so no
  change of the car can end a refusal. Decisions are modelled as in `SURVIVOR_LINK_RETRY`; as the
  soldier's update runs them, the stun's own end (`RefreshStunStateServer`) comes first in a frame and
  no decision is taken while he is stunned; `TryCreateNativeMineshaftTask` (the link's ask) is
  counted. (damage) On his way to the link start a production `HitEnemy` ends his link through the
  coordinator's `Interrupt` (`reason=damage or forced reaction`), raises `Stimulus` and holds him in the
  stimulus dwell, whose end raises `Outcome`; once the reaction is over he holds the same goal's link
  again. (stun) At the link start (within `BoardCommitDistance` of the staging point), holding no
  command for the car open at his floor, a production `SetEnemyStunned` ends that link through the
  coordinator's `Interrupt` with no `released` line; the stun's end raises one `Outcome` and the one
  decision answering it takes the link again. He boards, commands the car aboard (`reserved ...
  reason=noMission` after `boarded`), rides up and steps off, `released ... reason=arrived`, with no
  `tripRefused`. Every failure prints the asks, refusals and decisions with their causes. Mutant:
  `miss: true` at the interrupt ends fails it (`the survivor damaged on his approach, with the car
  parked idle, holds the same goal's link again once the reaction is over`).
- `PASS elevator link refusals (#1293 R4)` (was `PASS elevator session (#874 N5)`) is gone: its
  PathfindingLib `Elevator` step refusal (`refused:elevator`, `RefuseResult`) went with the smart-path
  bridge (#1305 G1) and its `cabinGoal` refusal with the trip's cabin-goal rule (#1305 G3). The
  session's smart-floor (`nativeCar`, `callAnchor`) and lip-clutter lane rows went with the session.
- `PASS #1305 G1 (R15) CabinLinkMemberIsStranded` (new, M5): 2026-10-04 round 1
  (`blacksite-pass-5/playtest-2026-10-04-1003/LogOutput.log` 11059, 11721, 12053) at the log's world
  coordinates, no offset. A landing round the link's start (1.08, -161.78, 1003.30) and the Rally goal
  (-14.07, -161.70, 1003.89), and a cabin floor round its end (2.33, -161.55, 1003.30), are baked with
  0.35 m of nothing between them; an `OffMeshLink` authored on a `MineshaftOracleChecks.BuildCar` cabin
  (ride point (2.99, -161.55, 1003.30), door normal -x as line 4551, the round's car for the row) joins
  them. Member 3, built by `NewLinkMember` on the log's mask 0xFDFFFFFF, is walked onto the link by his
  agent alone (no navigator tick, so nothing backs him off) until `isOnOffMeshLink`. No frame steps after
  that: `updatePosition` goes off and his body is put at the link's far end (2.33, -161.55, 1003.30), the
  SmartPath origin at t=294.23, more than `BackOffMaxMetres` (1 m) from the near side, so the back-off has
  nowhere to re-bind him (12053 `recovery=none`). The raw path on his mask from there to the Rally goal is
  complete (11059). With the director's
  inside main entrance at the Rally goal and a bare ship (inactive host, `_mission` set),
  `BoardingFact(member)` must be `Stranded` and `BlacksiteExtractionSequence.Departure(PersonnelClimb,
  [fact])` (one emitted call: it takes a span) not `Hold`; then his own `BlacksiteReachability.Route` to
  the Rally goal is `Unsupported` with gap `RefusedLink` while a member-less soldier walks the same floor
  there `Reachable`. Base ab10ecc5 reads `Route` (the cabin floor's walk was Complete, 11059) and holds.
  Mutant: `OnRefusedLink` in `B/BlacksiteReachability.cs` returning false fails it (`BoardingFact` reads `Route`).

These rows sit behind `NavigatorChecks` on the All path, which since #1788 W3-S2 runs past `C874_COUPLED_HOLD`
(#1206) to `PASS Blacksite native checks (All)`; `-Check Elevator` runs them alone: the boarding and link rows, the link-end rows, the #1233 S3
escort-anchor row and the mineshaft oracle rows, printing `PASS focused Elevator`. They do not
establish live multiplayer timing or visual acceptance.

## Elevator link end (#874 S6.5b, #1293 R4)

`ElevatorFloorChoiceChecks.cs` runs after the boarding checks and prints
`PASS elevator link end (#874 S6.5, #1293 R4)`. It supplies a real two-landing NavMesh where a
mid-level goal is reachable from one landing only. A fixture-local cabin publishes a top floor at y 0
and a bottom floor at y -12; the baked scene is a top plaza, a 30-degree ramp down from it to a goal
platform at y -7.5, and a bottom plaza that is its own island, with more than an agent's height of
clear air between the platform and that island so nothing paths across. The goal is nearer the
bottom by height (4.5 m against 7.5 m, the run's 13.79/23.45 ratio at fixture scale) and reachable
only from the top, which is RC6's shape: on 2026-09-09 `NearestFloor` sent member 0 down the shaft
for it (`LogOutput.log` L4485).

Since #1293 R4 the car is a link whose ends are its two landings: a member boards at the floor he
stands on and the target is the other one, so no goal picks a floor and there is no floor-choice
cache. Two disabled members with bound agents (one per plaza) ask the production
`TryCreateNativeMineshaftTask`; one fixture mission answers their `TryGetMission`, because the link's
lane lives in the mission broker. The rows: the mid-level goal has a complete walk from the top plaza,
so it is not ridden; from the bottom plaza the same goal rides bottom->top; the bottom-plaza island
rides top->bottom; two islands no landing reaches (one 6 m under the bottom plaza, one between the
landings) are refused `approachUnreachable`; and two members asking alternately about different goals
each get the other landing every time (the 0.5 s floorChoice flip of 2026-09-23 log 14036-14586 has
nothing left to flip). The old IL half (`ResolveTargetFloor`, `ChooseAdmissionGoal`, the S9.2 goal
chooser) went with those members.

Honest limit: the scene is fixture-local geometry rather than an extracted moon, so it proves the
rule and the wiring, not that a real mineshaft's corridors have this shape.

The action itself is exercised against the real cart component: the compiled `TryHandleApproach`
validates a standing point behind the cart body, the point stays inside the profile's relocation
budget and passes the production occupancy test, the standing point has a complete navigation path
from six metres out, and the worst-case settle that the profile's stop permits satisfies the
production `IsWithinNpcAttachDistance` gate while the 1.1 m movement default does not - which is
the defect this unit fixes. Negative cases: an obstructed handle is refused, reserves no operator
lane and spends the bounded probe budget; a handle with no navigation under it is refused and that
refusal matches the real navigation verdict; a relocated handle is re-probed to a new point inside
its gate; a combat hold followed by a release restores the baseline. Facing and dwell use the
production rotation step, `IsFacing` and `IsSettledForInteraction`.

Honest limit: the headless editor run has no frames, so locomotion is not simulated - the agent's
live `stoppingDistance` is read from the agent and the operator is placed at the worst case that
stop permits, rather than walked there. `TryAttachNpcServer`'s remaining halves (server authority
and `CanGrabMotionServer`'s cart ground sampling) need a spawned cart prefab and are not exercised;
its distance gate is. In-game acceptance still needs a Payload host run: watch an operator walk to
the cart handle, turn onto the cart, attach within the dwell and haul it, with no `pickup rejected`
or `attached cart did not haul` diagnostics and no objective withdrawal.

## Escort anchor across the car (#1233 S3, `ElevatorFloorChoiceChecks.RunEscortAnchor`)

Runs in `-Check Elevator` after the link-end rows and prints
`PASS escort follows the operator's storey (#1233 S3, #1305 G3, #1305 G5 D17)`. The source is 2026-09-27 round 3
(`round3-integrity-whistleblower.log:3146-4149`): the operator rode the mineshaft car down, the
escort's goal stayed on the top landing through two expiry refreshes and the floor choice for it chose
the top. On the link-end file's synthetic two-storey car (top y 0, bottom y -12), a real mission,
director, manifest and planner plan an operator holding a Reserved record and two record-less raiders on
the top storey. #1305 G5 (D17): only the first-ranked one (EscortA, the lower MemberIndex) escorts and
must hold a follow on the operator; EscortB holds no follow on him and its `ResolveSquadFocus` is
Search `sweeping while the operator works`, before the ride and after the pass. #1271 S2 (rule 2): a follow lasts while the
operator's attempt is open and it has a route in force, and no member thinks here, so the row issues
the operator its leg to the car's top landing before the first pass. The round's car is then put on
a round manager, the operator is warped out onto the bottom landing and issued its exit leg ending
where it stands, and the planner's own `Tick` runs on real frames (60 Hz capture step) for the
fixture's own 2.5 s (`PlannerPassSeconds`), longer than any discretionary replan the planner holds a
duty for. P1 first lets the planner finish its deferred first pass (the #1510 4 ms slice, at most one `Tick` per
member over real frames) before asserting the follow. For the escort: the follow still stands on the operator, `TryGetTaskGoal` is within
`BlacksiteResponsePolicy.OffStoreyMetres` of the bottom landing and off the top one, the
assignment's `Destination` is that task goal - #1305 G3: across the car it is the car's bottom
landing, the operator's side (`BlacksiteElevatorInteraction.TryGetCrossingLanding`, ahead of
`FollowSlot`'s trail slot), within `AgentRadius` of `LandingOf(bottom)` - under the same `seq`, and
(#1293 R4) the car's link, asked of the escort's own coordinator once the pass is over, takes him
from the top staging point to the bottom landing for that goal, so he rides the car. Boundaries:
the manifest's NetworkObject lookup is a map of the row's own bodies, the record is written into the
replicated list's backing NativeList and enumerated by index, the round flags answer false, the
director's inside entrance stands on the bottom landing, the storey entrance the operator's ring is
routed from (#1271 S2 rule 4), and only after the pass does the squad's mission answer
`TryGetMission` and `IsServer` for the link's lane. No member thinks, so the ride itself is not
driven here.

## One reachability oracle across the mineshaft car (#1262 P1, `MineshaftOracleChecks.cs`)

The source is the 2026-09-29 playtest (verdict pass 4). Three gates asked "can X reach Y" with a
raw `NavMesh.CalculatePath`, and the mineshaft car is not a navmesh edge. Placement refused every
Mineshaft cart candidate `noCartRoute:path`, because the goal (the inside of entrance 0) is on the top
storey. The fallback Salvage raid registered nothing on the floor below. The motion monitor judged
members at the car against a padded straight line. `BlacksiteMineshaftOracleChecks` builds that
shape around (-2600, 0, 2600) on physical layer 8 floors, baked with the cart route fixtures' vanilla
agent (radius 0.35, height 1, slope 55.9, climb 0.8):

- the top storey (y 0): the inside of the main entrance and the car's top landing;
- the bottom storey (y -12, the shaft height the fixture states): the car's bottom landing and a
  4 x 28 m corridor with no ceiling, holding the cart spawn pose 18 m from the landing and one scrap;
- an isolated pocket (y -17), 2 m past the corridor's end and 5 m below it, joined to nothing.

The storeys are joined only by `ObjectiveDoorChecks`' fixture car on a fixture round manager (cabin
trigger, floor anchors, bottom door anchor on +x; `BuildCar(owned, origin, shaftMetres)` is internal, and
the Raid group's mineshaft holder row stands it on the log's storeys). The landings are the native adapter's own
(`BlacksiteElevatorInteraction.TryGetNativeLandings`). The car's and the round manager's lifecycle is
skipped. When a `StartOfRound` is live, its physics mask gets layer 8 for the run and is restored.
Since #1305 G1 the oracle is the route service, `BlacksiteReachability.Route(in BlacksiteTraveller, from,
to, path, goalOutside)`, asked by reflection (`ServiceRoute`, with the traveller from its own factory).

`-Check Elevator` runs `Run` after the escort anchor, then `RunFlood`. Rows:

- `PASS Elevator/MineshaftOracle`. First the defect: a raw path from the spawn to the entrance is
  not complete. Then `Route(BlacksiteTraveller.Soldier(outside: false, SoldierAreaMask), from, to)`:
  spawn to entrance is `Reachable` with `Rides`, and its `Distance` is at least the two walked legs
  (measured independently from their own corners) plus the 12 m shaft. Entrance to the pocket is
  `PartialFrontier`, `Planned` and not `Reachable`. Its `ReportedRemaining` is its finite `Distance` plus the
  straight line it lacks (`EndToGoal`), and it `Rides`, because the bottom storey's partial end is
  nearer the pocket than the top storey's.
  Spawn to the bottom landing is walked (`Rides` false, `Distance` equals the leg). The line prints
  each verdict, the legs, the shaft and the raw status.
- `PASS Elevator/MineshaftOracleUnrouted`: a target 200 m above the scene, off every navmesh, is
  `Unsupported`, not `Planned`, and its `ReportedRemaining` is NaN (`Unrouted`, which every reader
  treats as no sample).
- `PASS Elevator/MineshaftCartRoute`: the `PayloadCartRouteChecks` query proves the bottom-storey
  pose to the top entrance. Its corners end within 1.5 m of the bottom landing, every corner is
  within 0.5 m of y -12, and `PayloadCartRouteScratch.WalkGoal` is the landing (0.25 m), so the
  footprint proof lands on the spawn's storey. `Route` for `BlacksiteTraveller.Cart` on the cart's mask
  (every area without `PayloadCartRoute.JumpArea`) rides too. A `[Payload] mineshaft cart route` line prints the pose,
  landing, walk goal, corner count and `rides`.
- `PASS Elevator/FloodOracle` (#1262 P3, its own outdoor scene around (-2600, 0, 2700), baked from
  boxes with the same agent): two plates at y 0, 4 m apart, joined only through a plate at y -2 by two
  ramps, so the plate-to-plate route turns on the dip (its lowest corner, measured from its own path,
  within 0.4 m of y -2). A `TimeOfDay` on an inactive object (`Flooded`, `currentWeatherVariable`
  -1, rise 0, `globalTime` 0) is `TimeOfDay.Instance` for the row; the previous one is restored. The
  soldier is a disabled `BlacksiteSoldierAI` with a bound agent, `isOutside` true. `Route(Soldier(soldier),
  from, to, path)` with the plane at y -1 (the corner 1 m under it) is `Unsupported` with a NaN
  `ReportedRemaining`, and `BlacksiteNavigator.RefuseFloodedGoal` refuses the same goal. The source:
  the navigator refused such a walk while `Route` called it Reachable, so P2's `route` boarding fact
  held the ship without bound. With `isOutside` false the same query is walked (the interior never
  floods). With the plane at y -3 the outdoor query is walked and `RefuseFloodedGoal` is false. The
  line prints the corners, the lowest corner and the four answers.

`-Check Raid` runs `RunSalvage` after the raid retrieval chain, on the same scene:

- `PASS Raid/MineshaftSalvage`: a no-contract mission (`_contract` None: `Default` mode, and
  `HasPrimaryObjective` false with the escort setting either way). The squad's door is the top-storey
  entrance, set through `BlacksiteSquadDirector.ConfigureRouteServer`. `PassageProven` is set through
  its own setter, so `Ship.SquadOnMoon` is true. There are two `FixtureCargo` scraps
  (`itemProperties` from `ScriptableObject.CreateInstance<Item>()` with `isScrap`, `scrapValue` 40,
  `isInFactory`, `grabbable`): one on the bottom storey (id 126201), one in the pocket (id 126202).
  The manifest fields four unspawned raiders (salvage is one item per alive raider, #1305 E2), so the
  limit is four and the single record below is the oracle's filter. First the defect: the raw path
  from the entrance to the bottom scrap is not complete. The
  manifest's own `DiscoverFallbackObjectives` then runs once. It must log
  `[Raid] fallback mission selected: Salvage` and write exactly one Salvage record, id 126201. The
  pocket scrap never registers. The line prints the record count and ids.
  Boundaries (nothing is spawned): the `WitnessCaptureChecks` NGO set, meaning `IsServer`, an
  uninitialised `NetworkBehaviour.NetworkManager` with `LocalClientId` 0 and `CanClientWrite`, with
  `SetDirty`, `MarkNetworkObjectDirty`, `NetworkBehaviour.OnDestroy` and (for the raiders)
  `EnemyAI.OnDestroy` skipped. The real
  `NetworkList.Add` still stores the record. The list's enumerator is served by index.
  `NetworkObject.IsSpawned` is true for the two scraps only. Their ids go through the property
  setters. The raid's diagnostic lines are captured.

Not covered here: calling and riding the car (the elevator interaction owns that), and the footprint
of the onward leg past the car. That leg's link-free half is proven here, and its footprint is
proven when the haul re-plans on the far storey. The motion monitor judges body displacement, not
`ReportedRemaining` (#1271 S1); it has its own headless suite (`BlacksiteMotionStallRegression`), not these rows.

## Landing search and touchdown navigation (#873)

The extracted-scene checks call the same sliced search as MoonEscalationState. Vow, Adamance
and Rend must each produce a supported site with a complete physical entrance approach and
return corridor. Adamance must reject the reported inaccessible western site. The optional
Assurance scene is diagnostic: a no-site result emits UNRESOLVED and does not count as a passing
landing scenario. Preserve that line with verification evidence and track it in #873. Measured
2026-09-11: the cached Assurance scene does produce a ground site (one approach in 695 slices), so
that diagnostic path is no longer the one it takes; see "Landing judge (#1305)" below for the
per-moon outcomes the cache actually shows.

Run.ps1 then touches each moon's sealed plan down in play mode (`VowTouchdownChecks.cs`, described
under the landing judge): the actual bundle with the runtime ship name, disabled legacy ramp, live
hull/closet/rail carving for a ground hull, open door, deck navigation and the plan's access links.
The touchdown passage proof must pass on the plan's access. The retained outdoor corridor is walked
outbound/inbound through native waypoint paths with physical support and clearance checks, and six
members are released in turn. Original extracted assets, networking, modded scene props and the
full soldier rig remain fixture boundaries.

The synthetic player-loop check still rejects the port-only site before flight and retains a
usable starboard ladder after carving. Ground/deck boundary cases cover floor identity after
renaming/reparenting, bounded native height approximations, absent physical ground, buried
navigation at a flat floor, genuine blocking walls, and a wall beyond the old eight-metre audit.
An open-ground peer fixture must clear two stationary teammates without oscillating at their
spacing boundary. A threshold collision shell can be approached within the entrance interaction radius; ordinary
walking destinations cannot use that allowance.

Pass -NavigationSettingsPath with the extracted project's ProjectSettings/NavMeshAreas.asset
for original native agent settings (radius 0.35, height 1, slope 55.9, climb 0.8 before deck
build overrides). PrepareMoonScenes.py accepts optional scene names; its default set includes
Offense, March, Vow, Adamance and Rend. Assurance can be prepared explicitly for diagnostics.

## Ship lip access at the Icebound touchdown pose (#874 N1)

`-Check CargoLanding` runs `BlacksiteCargoLandingChecks.RunLipAccess` after the cargo touchdown
scenarios and prints `PASS cargo landing lip access (#874 N1)`. Icebound seed 61689179 round 3
aborted at touchdown on `door to lip: route endpoint does not match physical floor ...
nearestNavDelta=(0.003, 0.006, -0.426)`: the eroded deck navigation ended 0.426 m aft of
`LipStep`, past the 0.40 m ship-floor bind, on a leg the landing search had already proven on its
own probe bake. The deck navigation ends where the drop link leaves from (`DropLinkStart` sampled
in the deck area); since #874 S3 the member walks there as an ordinary agent and the atomic lip or
rope crossing carries it over `LipStep` to the link end. The
search's probe shell and the touchdown share one bake (`DeckSources`/`DeckSettings`), baked in
the hull's own origin-and-yaw frame so the voxel phase belongs to the hull, not to where it stands.

The fixture puts the real `BlacksiteShip` at the logged origin (-151.23, 2.49, -45.47), yaw 0, on a
synthetic ground plane fitted through the logged foot contacts (FL -1.39, FR -1.54, BL -1.25,
BR -1.54). The bank is fitted by the production `TryGroundPlacement`, and the pose is swept
+/-0.05 m in x and z (nine samples). At each sample the search's own calls must plan the pose
(`TrySearchPlan`) and the search's `AdvanceCandidateDeck` must pass. The probe's lip-to-deck-navigation
gap must match the touchdown bake's within 0.05 m (a third of the 0.15 m deck voxel), and the
touchdown gap must not move across the sweep. The PASS line prints the fitted tilt, both gaps,
their largest disagreement and, as evidence only, how many samples the old `LipStep` endpoint would
still bind within 0.40 m. The same gap is appended as `lipNavGap=` to the `[UAT][Landing]` line
(search acceptance) and printed as `lipNavGap=`, just before `liveLeg=`, on the `[UAT][ShipAccess]
touchdown plan=sealed` line (touchdown). The
log gives only yaw and tilt, not the quaternion, so this is a sweep around the pose, not a replay.

## Ship exit and return through the one FIFO (#874 S3)

`-Check Transport` runs `ShipCrossingChecks.cs` (`BlacksiteShipCrossingChecks`) after the recovery
rows. Each row runs at 30, 60 and 120 fps on real frames, with six production soldiers bound to
the deck navigation of a real `BlacksiteShipController` (`WriteAccessServer`, `Build`,
`FinishNavigation`, `SealAccessServer` publishing the fixture's plan (`TrySearchPlan`); the world
throws unless the sealed hull reports `PassageProven`). Every soldier walks its planner goal through the
production executor: out by `EgressPosition` and `SetDestinationThrottled`, back by
`UpdateExtractionRoute` with a `MakeOrder` Board order to the manifest `BoardingApproach`, the
passage link start (#1219 C2), crossed by `TickJump`. The fixture never begins a crossing and never
requests the lane.

#1305 slice L adds `RunSealedTouchdown` (ShipCrossingChecks.cs), run before the crossing rows.
Touchdown publishes the plan the landing search sealed (`SealAccessServer`) and never re-judges it.
The row lands the shipped hull at a 14 m hover and at a ground pose on a synthetic floor, plans each
pose with the search's own calls (`TrySearchPlan`: the access and exit `TryAccess` proved,
`TryEgressSlots`, the `BlacksiteLandingApproach` entrance route) and seals it. After the seal it
asserts `PassageProven`, `AccessValidated`, one new `AccessGeneration`, `ExitPosition == plan.Exit`,
`EgressPosition(i) == plan.Egress[i]` for six members, the drop landing at `plan.Foot`, a complete
NavMesh path from the deck lip to the foot (the drop link), and exactly one `[UAT][ShipAccess]
touchdown plan=sealed mode=<hover|ground>` line. It prints one `PASS #1305 sealed touchdown <mode>: ...`
line per pose (two).

#1305 C7 rewrites `RunBurrowStarboardSeal` ("#1305 C7 Burrow cactus search replay", ShipCrossingChecks.cs), run
right after `RunSealedTouchdown`. Burrow round 3's search accepted a level ground pose at yaw 222.5 on
the starboard ladder (`LogOutput.log:19044`); touchdown then measured its live ladder-top-to-door leg
cut (`:19713`, `liveLeg=partial`). The Burrow scene bundle shows why: two vanilla cactus
`NavMeshObstacle`s (carving capsules, `carveOnlyStationary`) rise through the deck plate, one on the
starboard catwalk, one by the stern porch, and the search's probe deck cannot see them. The row stands
the two cacti on a level floor where they stood on that hull (their `size` must read back as the full
diameter and height), then runs the real `BlacksiteLandingSearch` with no hover over two sites
(`Seeds` patched): G, whose heading 0 is the Burrow pose, and G2, 24 m behind it. Every `Reject` is
captured with its pose. The search must refuse G at yaw 222.5 with `world carver on the deck at Burrow
cactus_3 ...` and seal ground at G2. The hull then lands on the plan with the cacti still standing, on
the production timeline (`BeginNavigationBuild`, `FinishNavigation`, `ApplyDoors` every frame,
`SealAccessServer` at Landed+1.5 s). The seal must publish the plan exactly (passage, access with the
drop landing at the plan's foot, generation +1, exit, six egress slots) and log one touchdown line
with no `proof=` verdict field, ending `liveLeg=complete`. On base the search seals G at yaw 222.5 and
the row fails.

#1305 C5 review adds `RunLadderTopGate` ("#1305 C5 ladder-top gate boundary", ShipCrossingChecks.cs), run
right after `RunBurrowStarboardSeal`. The search's ladder-top gate is base's, unchanged: deck navigation
within 0.4 m of the authored top and 0.15 m of its height, refused as `search ladder top has no
matching deck navigation`. `LadderLeg` carries it, so the re-landing's ground leg asks it too (after its
ship-floor check) instead of a 0.8 m deck sample. The row lands the shipped hull on a level ground pose
(`Land`, yaw 0, real deck bake, no enabled `NavMeshObstacle`) and moves the ground plan's
`LadderTopLocal` to four tops built from P, the deck navigation nearest the authored top, and E, the deck
edge nearest P (`NavMesh.FindClosestEdge`, outward = the side with no deck navigation): P + 0.14 m and
P + 0.16 m up, E + 0.39 m and E + 0.41 m outward. Per case it clears the search's `DeckProofs` (its key
ignores the top), runs the search's sliced `AdvanceCandidateDeck`, which must pass at 0.14 and 0.39 and
refuse with exactly that reason at 0.16 and 0.41, and the hull passage (`ValidatePassageRoutes`), whose
verdict must equal the search's, refusing only in its ladder leg. It logs `C5 GATE geometry ...`, one
`C5 GATE case=<v0.14|v0.16|h0.39|h0.41> search=<ok|refuse> hull=<ok|refuse> searchWhy=.. hullWhy=..`
line per case and `PASS #1305 C5 ladder-top gate boundary: ...`.

#1305 C4 review adds `RunSampledShift` ("sampled-shift", ShipCrossingChecks.cs), run right after
`RunLadderTopGate`. It builds the 6 m hover world, seals it, and replaces the hull's `_groundRoute`
with the Burrow round 3 legs (`LogOutput.log:20545-20583, 20847-20849`) at their logged XZ, laid flat at
P's logged height -13.68 on a floor baked for the row (0.04 m erosion, 0.02 m voxels). A not-walkable
box just past P = (145.47, -13.68, 67.83) makes `NavMesh.SamplePosition` (`ResolveNavMeshPosition`'s
8 m call) move P 0.25 m toward the member; P+1, 0.60 m ahead, stays on the floor. One production member,
placed on the deck and warped to a stance 1 m beyond the sample on the line from P, makes the corridor
request (`SetDestinationThrottled`, `groundRouteOutbound`); it must be `Issued` to P's sample, and the
stance must be within the advance radius (1.10 m) of the issued point but outside it from P. The
invariant: when `GroundRouteAdvanceDue` is true, `TryGroundRouteWaypoint` from the stance must not hand
P back. Then, warped onto the sample (0.25 m from P), the leg must be due, the follower must hand a
point after P, and the same request must re-issue onto that point (not `Unchanged`). It prints one
`PASS #1305 C4 sampled-shift: Burrow leg P ...` line. No frame is stepped.

#1293 R3, ground rows: after the deck-leg rows, a ninth member stands at the link start with the Board
order while the hull's step is `CargoLift`. `NotifyMemberBoarded` refuses him `boardingClosed`, and a
second of frames answers only the decisions production requests. The production
`EnterExtractionStepServer(PersonnelClimb)` then requests his decision, and he must begin boarding
(crossing, queued or boarded) within 10 frames. The hull's mission reference, its step byte and its
server flag around the call are fixture-owned for this row only.

- `RunHoverExit`: six rope descents from a hovering hull, then the return: six rope ascents from
  the rope foot. The row checks that at most one member crosses per frame, that `ship.Ladder` holds
  one occupant at most, and that each crossing lasts 1.3 s per 10 m of `DropHeight` to within one
  frame. It also checks the handover: once the lane frees, a member standing within 1 m of the link
  start begins within 0.5 s, and no member sits on a link waiting for more than two frames. No
  member may stand still on the deck for more than 4 s unless it is queued or crossing. The run
  needs six `begin=exit` / `completed=exit` pairs, six `begin=board kind=RopeAscend` /
  `completed=board` pairs, six `HasBoardedShip` and no `crossing=aborted`.
- `RunGroundExitAndReturn`: six 0.5 s lip drops out, then six ladder climbs back on the Board
  order. Since #1283 S4 each climb walks on from the ladder top to the member's seat, so its
  duration pin is the link length / 1.2 m/s plus the deck leg's metres (every crossing point after
  the top) / 2.2 m/s (`BlacksiteMotionPolicy.WalkApproachSpeed`), within one frame, and the
  `ShipLadder` lane must come free when the body leaves the ladder, after the link length / 1.2 m/s
  alone, within one frame. The deck leg adds `LongestDeckLegMetres` / 2.2 m/s to both limits:
  26.52 m, the longest deck leg measured (native Transport run 20260930-215046: the starboard
  ladder's top, forward along its catwalk to the door, down the aisle to the deepest row), 12.05 s.
  Each climber must land on the deck (area 3) within 42.05 s of the order, and the squad must read
  six `HasBoardedShip` within 47.05 s (before S4 they landed and boarded at 28.0-28.2 s against
  30/35; a rope return keeps 30/35): boarded is the completed crossing. The return line also
  prints the first deck route, ship-local, with the metres walked to each point. Five rows print on
  their own line and fail the run when they fail. `#1283 S4 board ends on the reserved seat:` all
  six `LadderUp` boards are measured on the frame they end, their end (baseOffset taken off) within
  0.05 m of the member's `BoardingSlot`, and again on the next frame, moved less than 0.05 m (the
  hull's seat hold, `ApplyPassengers`, leaves him there instead of the old 4.75-6.07 m jump from the
  top). `#1283 S4 back-to-back boarders all walk to a reserved seat:` all six `begin=board` lines
  carry `deck=`, no `[UAT][ShipPassage] deckLeg=refused` is logged, and the seat probe succeeds: the
  first frame a member walking his deck leg (crossing, off the ladder) stands inside the boarding
  area beyond every boarding row's reach (ship-local z > 7.0), a member with no reservation asks
  `TryDeckRoute` from the ladder top and must be given a route and a reserved seat. The six are put
  in `RoundManager.SpawnedEnemies` for that one call (production soldiers are in it; the fixture's
  are not), so it fails if `BoardingSlot` counts a crossing walker's body as standing in the aisle:
  every row would sit behind him. After those rows two more members are spawned on the deck by the
  production slot rule and given the production board crossing from the ladder mount.
  `#1283 S4 an abort on the deck leg leaves the body where it stood:` the first is ended by
  `ReleaseJump("captured")` a second past the ladder top; two frames later the body must have moved
  less than 0.05 m planar and 0.3 m vertical (his agent, bound on the seat at the top, is bound back
  under him). `#1283 S4 an aborted board crossing frees its seat for the next boarder:` his
  reservation must be gone and the second member, with none, must be offered exactly that seat
  within 0.05 m: rows are tried deepest first, left column first, so with the six on rows
  2.7/4.0/5.3 the freed (-0.65, 6.6) comes first; a kept reservation would give him (0.65, 6.6).
  `#1283 S4 a refused deck leg logs deckLeg=refused and ends at the top as before:` a box across the
  starboard catwalk between the top and the door (removed afterwards) refuses the second member's
  deck route; he must log exactly one `[UAT][ShipPassage] deckLeg=refused reason=` line, his
  crossing must have no deck leg, its `End` and his body on its last frame within 0.05 m of the
  ladder top (+lift), and once boarded the seat write must put him within 0.05 m of his
  `BoardingSlot`. In a 60 fps return with `-RenderDirectory`, member 0's climb over the top and
  walk to his seat is rendered as `s4-board-ladder-90`/`-95`/`-100` and
  `s4-board-deck-25`/`-50`/`-100`. `StrayEgress` first warps one member onto the ground drop zone
  without a crossing and requires his duty to resolve Rally, not Egress, so he boards with the rest.

Unity lets only one agent occupy an off-mesh link at a time, and it holds the next agent off the
link until the current crosser calls `CompleteOffMeshLink`. An exit waiter therefore stands on the
link's approach instead of parking on the link. A board waiter asks from the link start directly
(`WaitingToBoardDirectly`), so `IsQueuedAtShipLink` is true for him while the FIFO names another.

`-Check CargoLanding` runs `RunCrateOrder` against the real controller, with the shipped crate
seeded aboard. On a ground landing the crate holds the lane from its first grounded rendezvous tick
(#1219: not before the hull is grounded) until
its layout is decided, and the lane is empty afterwards. On a hover landing the crate never holds
the lane while a member is still aboard. Once the last member has left, it requests the lane on
the next tick, holds it on every cable tick, and releases it on the ground.
The crate-order rows seal a plan instead of validating (#1305). The cargo-touchdown obstruction
rows ask the re-landing passage proof `TryProvePassageServer` with the ship's own crate ignored (as
`ProveRelandingServer` passes it); the "proven passage releases the cache" step is now the
touchdown seal. The three "unattached cargo, motion 0/1/2, must obstruct" checks are deleted: that
motion rule lived only in the deleted `ValidateAccessServer`.

`-Check Elevator` runs `CheckLinkAtomic` (#874 S3, #1293 R4) at 30, 60 and 120 fps: at 40 % of
the 37 m ride, the extraction order (`IsRaidWithdrawing` and `Returning`), the planner's Board
request and a production `SetEnemyStunned` must leave the link committed, the body's writer the
`Crossing` and the agent without a path. The link must complete within 20 s of the order, step the
body off on the target landing with the agent handed back, and log `released` exactly once with
`reason=arrived`; no line may say `fallback` or `result=interrupted`.

## Departure occupancy probes (#987, #1219)

`-Check Transport` runs `DepartureProbeChecks.cs` (`BlacksiteDepartureProbeChecks`) first and prints
`PASS departure occupancy probes (#987, #1219)`. It is the probe half of the deleted
`RendezvousDepartureChecks.cs`, ported to the current API; that file's policy rows tested the
deleted `BlacksiteRendezvousPolicy` and stay deleted.

It adds a real `BlacksiteShipController` to a bare GameObject two kilometres out and twenty metres
up, patches `NetworkBehaviour.OnDestroy` to a no-op for the teardown, writes the 2026-09-12 hover
gear (13.97 m rappel, drop at `DropZ`, top at `BlacksiteBoardingGeometry.LipStep`) straight into the
NetworkVariable backing fields, and drives the production probes by reflection: the door button's
`DoorwayOccupied()`, the lift-off's `Occupied(DoorwayProbeCenter, DoorwayProbeHalf, ignoreSoldiers:
true)`, the `Body` sub-term of `LadderHold()`, and `PlayerAboardShip`.

It asserts that forty, and then three hundred (past the 256-slot cap), of the ship's own child
colliders in the doorway box are not an occupied doorway, while a crawler in that saturated box is
and loose cargo is not; that the hover ladder column is bounded, so a body halfway up the rope is not
on it while a body at the rope foot or on the deck lip is, and one more than a body column over the
lip is not; and that `PlayerAboardShip`, the hover station rule's `PlayerAboard` veto, holds for a
player on the lip, the deck band, its outboard edge and the cabin, and not for one off the side, at
the rope foot, dead, or inside the facility.

The #1219 row adds the production `BlacksiteSoldierAI` component, disabled, to a collider in the
doorway box: the door button still counts him, the lift-off's doorway probe does not, and the
ladder column's body probe does not count him at the rope foot either.

## Landing judge (#1305)

`BlacksiteLandingSearch` decides the landing once, before flight, and seals it as a
`BlacksiteLandingPlan` (origin, rotation, access, exit, six egress slots, `CorridorClear`): ground
where the full ship fits and the drop, staging and entrance legs are proven at the pose, otherwise a
hover over a rope foot a flood of the connected outside navmesh reaches from the entrance
(supported foot, step-off, a hull- and column-clear air pose, the walk to the entrance; the egress
fan is best effort, padded with the exit). The hover is the first foot in walking order whose chain
completes with a clear corridor. The nearest foot whose chain completes only obstructed is kept,
and it is the plan (`MaxAltitude`, `CorridorClear = false`) only when the flood ends with no clear
foot. The 6 s ground share is the ground-to-hover handoff on the search's work clock; there is no
deadline and no fly-over fallback. The search ends without a plan only when the entrance is
unresolved or the whole outside navmesh has no rope foot. Touchdown publishes the plan
(`SealAccessServer`) and only logs whether its own passage proof agrees.

`-Check Landing` runs exactly this: the four synthetic rows in `EditorChecks.cs`
(`-blacksiteCheck Landing`, result marker `PASS Blacksite landing judge rows:`), then the per-moon
judge loop and the per-moon touchdown loop below. `-Check All` runs the synthetic rows inside the
editor checks and both loops after the touchdown carving check. Both loops report every moon and
fail the run at the end; a moon whose scene is absent is skipped.

```
./tests/BlacksiteLandingCombatChecks/Run.ps1 -ProjectDirectory <private copy of _fixtures\landing-moons> -BundlePath runtime-assets/blacksite-ship.bundle -ContractsBundlePath runtime-assets/lgucontracts.bundle -Check Landing
```

Synthetic rows (no extracted moon; ground is impossible on all four, no hull-sized apron):

- **H1 far foot**: a 3 m strip whose first 170 m from the entrance lie under a roof 2.6 m up (the
  rope column from every foot there hits it), open sky beyond. The search must seal a hover plan
  whose foot is more than 150 m from the entrance, whose rope foot steps off to the plan's exit, and
  whose retained route re-proves from the exit to the entrance and back on its own corners. It fails
  on a 150 m cut-off, a near-entrance seed set or a cap on the feet tried.
- **H2 narrow foot**: the only open-sky ground is a 1.4 m walkway between 2.5 m walls. The row
  asserts the walkway refuses `TryEgressSlots` at the plan's step-off (its premise), and that the
  search still seals a hover plan with six egress entries, each walked to from the rope foot, and
  the same foot and route proofs as H1. It fails when the six-slot fan chooses the foot.
- **H3 clear foot preferred**: a 3 m strip whose first 21 m from the entrance lie under a slab
  40 m up. The slab is above every pose's hull and the ground-seed probe and below the 35.5 m a
  descent column needs, so every pose over those feet is refused by `BlacksiteFlightCorridor.Clear`
  while its hull and rope column stay clear. The nearest feet complete only obstructed. The plan's
  foot must lie past the slab, with `CorridorClear` and the altitude `Clear` proves at its pose. It
  fails when the first complete foot is the plan.
- **H4 obstructed last resort**: the same slab over a whole 28 m strip, so no foot has a clear
  corridor. The row first seals the strip with the slab removed; that plan's foot is the nearest
  complete foot. With the slab, the plan must have that foot, `CorridorClear = false` and
  `MaxAltitude`, at a pose `Clear` refuses. It fails when no clear corridor means no plan, or when
  the last resort claims a clear corridor.

`LandingJudgeChecks.cs` (`BlacksiteLandingJudgeChecks`, `-blacksiteMoon <moon>`) runs once per
cached moon. Expectations: ground on `Level3Vow`, `Level10Adamance`, `Level5Rend`; hover on
`Level1Experimentation`, `Level2Assurance`; either on `Level8Titan`, `Landslide`. Passes:

1. An entrance lifted 200 m must end the search within three slices, unfound, before any candidate,
   support ray or hull query, with the approach's own refusal; it prints `[UAT][Landing]
   outcome=none, ...`.
2. **Judge pass** (4 ms slices): `Found`, the moon's mode, one approach, six egress slots, a foot on
   outside navigation, and the corridor: a ground plan, or a hover with `CorridorClear`, carries the
   altitude `BlacksiteFlightCorridor.Clear` proves for its pose; an obstructed hover flies
   `MaxAltitude` over a corridor `Clear` refuses. A ground plan is found inside the 6 s ground share
   (Rend under 120,000 support rays, the #1293 P2 cabin pre-test bound); a hover plan follows an
   expired share (ground work at most 6.1 s) or a ground phase that tried every site
   (`HANDOFF <moon> groundWork= groundShareExpired= groundSitesLeft=`). It prints the
   `[UAT][Landing] outcome=ground|hover, ...` standalone-search shape (no cache field).
   The repeat-visit row below also asserts that `cache=` is the final field, after `lipNavGap=`.
3. **Slice budgets**: the search re-run at 2 ms (the outside-ship slice) and 8 ms must seal the same
   mode, origin, yaw, foot, approaches, support rays and hull queries (`BUDGET <moon> ...`).
4. **Blocked passes**: `UnknownColumnSlab` (40 m slab half the corridor floor up the judge pose's
   column) and then `UnknownCorridorWall` (60 x 60 m across its leg 90 m out, every rung) must each
   be refused at the judge pose by `Clear`, and the search must still seal a plan. A clear plan's
   flight, out and back, keeps the hull off the obstacle (`FlightClear`) and climbs before the leg
   (`FlightShape`). A ground plan is always clear; a hover plan reports its corridor honestly: clear
   means `Clear` proves its altitude, obstructed means `Clear` refuses and it flies `MaxAltitude` (the
   corridor is a movement obligation, never a reason a foot does not exist)
   (`CORRIDOR <moon> blockedColumn|blockedCorridor: ...`).
   `DepartureHide` (`EditorChecks.cs`, #1702 D3): the hide share equals `LegShare`, the hull is hidden at
   departure fraction 0.48 (8.64 s of the 18 s departure), and the host despawn never comes before the hide.
5. **Landslide replay**: the search's ring seed 18 m east and 3 m north of the entrance at headings
   1 (yaw 265.5, the live 2026-10-02 touchdown pose) and 2 (yaw 270.5, the base fixture's
   blocked-corridor pose), placed by `TrySupport` (and its bank) and asked the search's own
   `BlacksiteBoardingGeometry.TryAccess`. Neither may be accepted; a pose that reaches the drop leg
   must be refused with `drop to staging`, blocked by moon geometry (not a Blacksite hull or probe)
   within 2 m of live's block point (-131.59, -2.17, -43.58), where live struck `Cube (28)`; at
   least one pose must reach that leg. A pose refused earlier is logged as a fixture-vs-live fact
   (`REPLAY Landslide ...`, with `namesCube28=`). Base accepted 270.5; touchdown refused 265.5 after
   flight.
6. **Repeat visits (#1788 S2), every cached moon**: after both blockers are removed and the
   Landslide replay (when applicable), four `BlacksiteLandingPlacementJob`s run asynchronously on
   `EditorApplication.update` at the judge's 4 ms slice budget, with the same entrance, crew ship,
   nodes, mask, foot-to-deck and six members. A unique temporary directory holds `landings.json`;
   the header is `("fixture", "fixture-ship-hash", LandingPolicyVersion)` and the key uses the moon,
   a fixed fixture-only per-moon ID, members, crew ship and foot-to-deck. Cleanup removes the
   obstruction, synchronizes physics and deletes the directory on success or failure.
   - **Visit 0, disabled**: `cache=disabled`, no store file, and exactly the judge's origin, yaw,
     support rays and hull queries. Catches the off switch changing the search.
   - **Visit 1, miss**: `cache=miss`, then a `written` cache log; the same judge pose and counters,
     an existing store file, and a fresh store's `Lookup` returns `Candidate` with the sealed origin.
     Catches the cache path changing a first visit or failing to persist a full-proof seal.
   - **Visit 2, hit**: a new job on the same store reports `cache=hit` and re-proves a candidate
     within 0.01 m / 0.1 degrees of visit 1, using strictly less `TotalWorkSeconds`. Total slices,
     nominal work and wall seconds are reported; `REVISIT_WORK <moon> hitToMissRatio=<0.000>` reports
     the work ratio without asserting a ratio threshold. Catches an expensive full-search hit or
     a hit sealing a different pose.
   - **Visit 3, stale**: a 2 x 2 x 2 m Default-layer `BoxCollider` uses the cached rotation at
     cabin local center `(0, 3, 0.675)` (at the air pose for hover). The fixture
     first checks that this invalidates the cached hull itself, not just its flight corridor. The
     next job must log `stale` with a named failed check, hand over to a full search, seal more than
     0.25 m from visit 1, then log `written`; a fresh disk lookup must return that replacement
     origin. Catches flying a stale pose or keeping the old persisted seal. If the obstruction
     leaves a moon with no landing, that moon fails explicitly as a **fixture limitation**, not
     a skipped assertion or a pass.

Each completed visit is logged and written to `<moon>-judge-results.txt` before the unchanged
`PASS landing judge (#1305): ...` line; failed assertions retain the completed visit lines and
exit 1 with the moon, visit and broken assertion. The per-visit format is:

```text
REVISIT <moon> visit=<0|1|2|3> cache=<outcome> mode=<ground|hover-clear|hover-obstructed|none> origin=(x, y, z) yaw=<0.0> slices=<n> work=<0.000>s wallSeconds=<0.00> supportRays=<n> hullQueries=<n> log="<the job's cache log lines joined by ' | '>"
```

Origin coordinates use two decimal places; `origin=none yaw=none` records an unsealed failure.
`slices` and `work` are job totals (including a refused probe); support rays and hull queries come
from the job's final `Current` search. The existing `JUDGE`, `BUDGET`, `CORRIDOR` and `PASS` formats
and their assertions are unchanged.

Every pass prints `JUDGE <moon> pass=<judge|narrowSlices|wideSlices|blockedColumn|blockedCorridor>
sliceMs= outcome= mode= origin= yaw= foot= corridor= altitude= slices= wallSeconds= searchSeconds=
supportRays= hullQueries= work=`; `<moon>-judge-results.txt` carries the judge, slice-budget,
corridor, refusal and replay lines.

`VowTouchdownChecks.cs` (`BlacksiteVowTouchdownChecks`) runs the same search per moon and touches
the sealed plan down as `SealAccessServer` publishes it: the real hull at the plan's pose (a ground
hull's carving through the player loop, a hover hull carves nothing), deck navigation, the plan's
access links, then the ground plan's ladder leg, ladder top to the door, through
`BlacksiteShipNavigation.TryLadderLeg` (the leg the search's deck proof walks) must pass on the real
hull (`TOUCHDOWN PROOF <moon> ladderLeg=ok|fail|none`; `none` for a hover plan), the retained
route must re-prove out and back on its corners and be walked both ways
through native waypoint paths, and six members are released one after
another: ground onto bound deck slots, hover from a deck slot down the rope link to the plan's foot
(a complete navigation path) and on to that member's egress slot. The per-moon touchdown gate is now
that ground ladder leg on the real hull (`TOUCHDOWN PROOF <moon> ladderLeg=ok|fail|none`); drop to
staging and egress are proven by the search before flight, since touchdown never re-judges (#1305).

Scenes: `Assets/Moons/<moon>.unity` plus its `.navguid`. The repo's shared moon fixture
`<artifacts>\<Repo>\_fixtures\landing-moons` (`.agents/scripts/artifacts-root.ps1 -Fixture landing-moons`)
holds all nine cached moons once seeded. Seed it under its `.lock`, as `.claude/skills/landing-moons-ab/SKILL.md`
step 3 shows, from a prepared project that has them. `Level8Titan` comes from the vanilla AssetRipper
export and `Landslide` from the Generic Moons
`landslidescene.lethalbundle` ripped with AssetRipper 1.3.12 (its `EarthboundScene.unity`, root
`frozenlakeold`, copied to `Scenes/Landslide.unity` and prepared with `PrepareMoonScenes.py ...
Landslide`, which merges into an existing `inventory.json`). Run against a private copy of the fixture
(under `<artifacts root>\scratch\`, deleted after), never the fixture itself.

## Firing and dog recovery regression (#903 / #874)

FirePoseChecks loads the compiled aim-pose component with a real AnimatorController. Safe
aim/recoil transitions can fire, including fully overlaid standing patrol; reload, hit, death,
busy hands, unfinished pose weights and unsupported patrol cannot. This checks the readiness
gate rather than the full soldier skeleton or a multiplayer presentation.

NavigatorChecks invokes the compiled combat approach helper on a real baked floor: the target
is approached by four metres, a physical wall missing from navigation blocks that advance,
and close/unreachable targets do not produce a shuffle. VanillaRosterChecks completes the
native dog capture, verifies cleared lunge/kill flags, invokes EnrageDogOnLocalClient for a new
noise and requires its destination to update. Existing native clocks and cleanup checks remain.

Gameplay acceptance: replay Vow and Adamance, watch raiders reach the entrance and return by
ladder; then fight a dog and spider with multiple soldiers. Confirm the dog pursues again after
its first kill and aligned soldiers fire complete bursts or deliberately reposition. Capture
Landing, ShipAccess, Navigation, CombatMovement and CombatDecision logs with host/client video.

## Catwalk and observed clutter follow-up (#873 / #872)

The Vow replay starts real agents on the ground beneath their validated slots and calls the
production deck activation helper; all six must bind back onto the correct deck.

## Player rows and response (#898)

`RunNative.ps1` includes `PlayerKnowledgeChecks.cs`, which exercises the built Company DLL on
the navigator's real baked floor and prints `PASS #1293 R1 (b): ...` and
`PASS built player knowledge (#1293 R1 table): ...`. Four soldier components have distinct native
NetworkObject and NetworkBehaviour IDs; fixture player subclasses register the native player
component in Unity. Player input subscriptions, Awake and outbound voice are fixture boundaries.
A player's knowledge is his Player row in the director's squad table, keyed by his NetworkObjectId
(the fixture sets 5010 and 5020): a sighting is the table's `Saw` write, the radio its `Told` write,
and the director's real `UpdatePerceptionServer` forgets ineligible players and expires rows after
`MemorySeconds` (14 s). The mission's `IsServer`/`IsInitialized` answer true only for the fixture
mission and only during a pass; `TryGetWorld` and `IsPlayerCombatEligible` are answered only for the
rows that read through a member. Assignment, route selection and job retention use compiled
production methods. Fixture teardown skips unspawned network-variable initialization.

Row (b), first, on an empty table: a `Told` player row 7 m from a rifleman makes the squad aware but
gives him no combat target; the same point seen by another member's eyes is his target with no
sightline of his own (#874 S10.3); and a report on a row a member's eyes hold does not downgrade it
(it stays `Saw`, in sight, at the seen point, still the target) - the #314 locality rule as the
row's source. Then: one member's sighting is the squad's row and interrupts all four available
duties, a distant member is `IsAware` but holds no sight bit, hidden movement and a world change
do not alter the row, distinct complete native routes, checked frontiers, two stable trackers,
casualty handoff, selective ignore and death/disconnect forgetting through the real pass, and a
reported entrance transition. The search lasts while its row does: a contact last seen 13 s ago
keeps its row, tracker and assignments; a sighting then is `Reacquired` and is not announced again;
at 15 s the pass expires the row, the search ends (no row, no assignments, no tracker, no
`_playerSearches` entry) and the retained duty resumes with its original budget; a sighting after
that is `New`, summons the crew again and is announced afresh (`Announce(slot)` lives on the row).
Raid cleanup is an empty table after `director.Reset`. The ignore fixture supplies the optional
authoritative predicate; it does not emulate player visibility by moving the real player.
`BlacksiteJobLifecycleRegression` also verifies that a 60-second response suspension preserves
assignment identity and only the remaining travel budget is consumed after resumption.

These checks do not constitute a host/client session or prove search pacing in a generated
facility. Gameplay acceptance: let two spotted players split behind cover, verify distinct
trackers and crew assistance on a new sighting, remove a tracker, then reacquire inside and after
14 s. Capture World, PlayerSearch, Member, Job and CombatDecision logs alongside the clip.


## Melee close-in (#874 S2.1)

`MeleeApproachChecks.cs` runs last in `NativeChecks.Run`, after the action-approach checks, on four
NavMesh surfaces it bakes from its own physical geometry around (300, 0, 300): open ground, ground
plus a full-width wall pair with a 1.3 m doorway, a 2.5 m ledge reached by a ramp, and the same
ledge with the ramp removed. It bakes at the installed game's authored 0.35 m agent radius, because
the editor's 0.5 m default erodes a real doorway out of existence. The compiled `EngageBaton`, the
compiled combat controller and the compiled navigator run unchanged against a `FixturePlayer` with
a real capsule.

Scenarios: the two-sided minimum-range/stand-off/stop/gate arithmetic, the lane clearance and the
profile's settle slack (the 0.95 m clearance is not the physical radius sum; S2.2 measured that at
0.78 m, a 0.4 m player CharacterController against the 0.38 m solid soldier body capsule); the
combat navigator slot, its precedence against a door override, and the fact that a non-order
behaviour commit releases the order slot without touching it; the attack gate measured from the
worst settle the stop permits, where the 1.1 m movement default legitimately falls outside it; in
reach but off the facing cone, where the actor must turn rather than issue another destination; a
contact inside the minimum reach at 1.57 m and at the 0.78 m physical minimum, which must never
enter `Swing`, must name `inside minimum reach: range=…`, must place its back-out in the settle band
on its own side of the contact and must make that back-out longer than the agent's own arrival
tolerance, while a contact one centimetre outside the minimum still attacks; a
stationary contact approached from four bearings at 30 and 60 FPS; a contact walking away at
2.6 m/s; a contact walking straight through the actor's centre; two and three attackers converging
on one contact; a 1.3 m doorway; a 2.5 m ledge with a ramp and then with no route at all; a contact
standing on a 0.6 m crate that is a real collider and in no bake; and the
release paths (cleared target, travel hold, blocked approach, disabled tick, navigator baseline).

The ledge and the crate are the two halves of the #1010 lane-floor rule and they answer opposite
ways on purpose. The lane ring is laid on the floor the CONTACT is standing on - a contact within an
agent radius of the member's own feet is on his own floor, anything further is resolved by a ray
down from the contact - so the baked ledge puts the ring on the ledge and the ramp is walked to it,
while the unbaked crate top puts the ring 0.6 m above the mesh, refuses all six lanes for want of
ground and takes the blocked-approach stance with the melee stop released. That refusal is #874
S9.4, bought with the 2026-09-09 stair's `stopOwner=combat, stop=0.15, remaining=Infinity`;
`CombatVetoChecks` pins the same answer for an unbaked 0.75 m stair landing
(`S94_COMBAT_POINT_IN_BLOCKED_VOLUME`). Letting a member strike a crate-top contact from the floor
beside it would be a change to that stated rule, not a lane-floor tweak, and would have to be made
in both places.
Every think asserts the readiness, the stop distance and its named owner, the movement owner, the
path status to the issued goal, the measured range and angle, that a close-in never re-issues a goal
the agent already considers reached while the contact is out of reach, and that no close-in reports
repositioning without moving for more than one think while a complete path exists.

Honest limits. The headless run is one synchronous frame, so **locomotion is simulated**: the
fixture recomputes the real navigation path to the destination production issued and walks the
actor along its corners at 3.6 m/s, stopping where a braking agent stops - the agent's own live
`stoppingDistance` short of the goal. Unity's steering is not run. `Time.time` cannot advance
either, so the production 0.18-second destination throttle is released by hand only once the
fixture clock says 0.18 seconds have passed, and the baton phases read a fixture server clock.
Player combat eligibility, server authority, the replicated baton variable's write path, the
smart-path coordinator and the two game singletons are fixture boundaries; line of sight is not,
and the production linecast runs against the fixture's real colliders. The baton visual is a stub
and no swing sweep is executed - `ReactiveChecks` covers the sweep against real physics.
`BlacksiteReactiveRegression` covers the same stand-off/stop/gate/lane arithmetic without Unity.

Extended for #874 S10.1 and S10.4. `S104_COVER_RING_INSIDE_GATE` asserts that every one of the
twelve melee slots `BlacksiteCombatPolicy.CoverRingRadius` offers satisfies
`BatonSettlesInsideGate`; on the unchanged tree that method does not exist, the documented literal
from `BlacksiteObjectiveManifestController.Players.cs:237` (`melee ? 1.6f : 6f`, plus 0.6 m on the
outer six) stands in, and every slot fails on the number itself. `S101_MELEE_MOVING_TARGET` commits
a swing at 1.90 m on the nose, then translates the contact laterally at the vanilla 4.6 m/s walk
from the commit instant, drives each of the three authored swings to its own `ActiveFrom` frame and
asserts the contact is inside the band the weapon connects over; `S101_MELEE_SPRINT_BREAKS` repeats
it at the 6.6 m/s sprint from the outer gate and asserts no swing lands beyond the band plus
`SwingAbortMargin`, the production abort rule (#1788 W3-S2), and `S101_MELEE_SPRINT_LEAVES` steps the
sprint up until the contact leaves each band by 0.05 to 0.40 m more than that margin and asserts the
swing breaks inside `SwingAbortWindow`, so the fix cannot become a homing attack.
Both drive the production destination whatever it is, which is the measurement: on unchanged code
the actor travels 0.00 m through the windup and the contact is 4.21 to 4.91 m away at impact. The
connect model is the band `MeleeReachChecks` measures on the real bundle with the production sweep
(`S21B_REFINED`), because this fixture's baton visual is a stub and it executes no sweep. The two
files share one reproduction ledger (`BlacksiteCombatVetoChecks.Record`/`ThrowDeferred`): a new
Stage 10 case records its verdict rather than throwing, and the last of them - this file, which
`NativeChecks` runs after `HandoffChecks` - throws the aggregate, so one baseline run records every
failing case instead of aborting on the first. In a passing run the ledger is empty.

## Combat point in a blocked volume (#874 S9.4 combat clause)

`CombatVetoChecks.cs` runs from `HandoffChecks.cs` and emits
`PASS combat point in blocked volume (#874 S9.4)`. It bakes its own floor around (700, 0, 700), builds
one baton member with a compiled combat controller and a `FixturePlayer`, and owns the server clock
the way `MeleeApproachChecks` does.

- `S94_COMBAT_POINT_IN_BLOCKED_VOLUME` stands the contact on a 0.75 m unbaked stair landing, further
  from the mesh than the agent's own 0.45 m radius, and asserts the close-in reports
  `ApproachBlocked` with the melee reach contract released. On unchanged code the 1 m lane sample
  snaps the goal down onto the floor below and the member reports `Repositioning` with
  `stop=0.15, stopOwner=combat` - the run's `stopOwner=combat, stop=0.15, remaining=Infinity`.

Progress is measured as the member's own range to its issued lane rather than
`NavMeshAgent.remainingDistance`, which never leaves `pathPending` in a headless run and is
`Infinity` throughout; production reads the same physical quantity for the same reason.

PASS line: `PASS built melee close-in on real baked navigation with simulated locomotion: combat
owns a 0.15 m stop under its own name that a non-order behaviour commit cannot release; melee reach
is the measured annulus 1.62-2.17 m, and the 1.72 m stand-off keeps the whole settle band
1.72-2.07 m inside it with 0.10 m at each end, outside the 0.95 m lane clearance (physical minimum
0.78 m); in reach but off the 35 degree cone the actor turns instead of re-pathing; a contact inside
the minimum reach is stepped back out to the settle band under its own named reason and never swung
at (1.57m=Repositioning/Drawing, 0.78m=Repositioning/Drawing, 1.63m=Acquiring/Drawing); stationary
contacts from four bearings at 30/60 FPS reach the gate (first attack 1.37s after a 1.23s draw,
repeat swings every 2.10s); a 2.6 m/s retreat is run down in 3.02s; a
contact crossing the actor's centre never puts the goal inside the actor and never puts it on the
far side of the contact; two and three attackers hold separated lanes (2 in 1.37/1.37s, 3 in
1.37/1.37/1.37s); a 1.30 m doorway is routed through in 1.52s; a 2.5 m ledge is climbed by its ramp
in 4.67s and refused with a named reason when severed; and
the contract is released on cleared target, travel hold, blocked approach and disabled tick with the
navigator back on its baseline.`

Gameplay acceptance: on Vow or March with host and one client, let a baton raider meet a player in a
corridor and in an open room, back away from it at walking speed, walk straight past it, and stand
behind it. Then bring two and three raiders onto one player, and put a player through a doorway and
up a staircase. Every raider must either swing or log a named `[UAT][Melee]` obstruction; none may
stand out of reach reporting movement it is not making.

## Guard backup and idle autonomy (#874 S1.4/S1.5)

`RunNative.ps1` includes `BackupChecks.cs`, which bakes its own multi-storey NavMesh around
(200, 0, 200): a lower floor, an upper floor six metres above it, and a 23-degree ramp between
them, plus a second bake without the ramp so the storeys can be severed on demand. #874 S7.6 adds
two disconnected storeys: an island 2.5 metres up, inside the four-metre off-storey threshold, and
an elevator-only storey thirty metres down that is its own bake, added only for the scenario that
needs it. Four soldier
components (two rifle guards, an operator and a helper) carry distinct native NetworkObject and
NetworkBehaviour IDs. Server identity, outbound voice, network identity resolution and the
replicated list's ownership/dirty marking are fixture boundaries; dispatch, phase transitions,
support selection, path calculation, reservation release, operator selection and idle choice all
execute compiled production code. Because the whole run is one synchronous editor frame, the
fixture resets the per-frame candidate-route budget explicitly and only expires the support cache
when the previous pass was deferred, which is exactly what successive frames do in play.

Scenarios: damage reported upstairs dispatches both guards and each selects a separately reserved
upstairs support position with a complete route via the ramp, and an advancing guard is not
released by its own budget; a guard the monitor reports `stalled` (the planner's `NoteStalled`,
#874 S4) keeps its post and ends nothing (row (iii)); a contact
moving inside the room retargets without restarting travel while a materially different storey
restarts it; a casualty call uses the casualty position; a single surviving guard answers alone;
a reported point on the guard's own storey with no reachable standing point on it falls back to a
reachable entrance-side hold and, with the entrance unreachable too, the guard holds at its post
instead of ending the response (row (b), #1271); a dispatched guard's Payload
reservation is released as an Interrupted attempt and no dispatched guard is selectable as an
operator while an uncalled raider still is; and an idle helper on the operator's lane clears it to
a reachable off-lane covering position, then holds that position across repeated idle ticks without
alternating goals, never lets the idle reposition become the progress yardstick, and reports
blockage after a bounded number of refused choices. Row (h), the cleared position being off the
lane and reachable, is a standing idle-helper failure that stops the group; it predates #1271.

#1271 S3b makes backup a post, and two rows print their own `PASS` line before (h) can stop the
group. Row (iii): the first report opens the post, and two more reports 8 s apart with a motion
stall between them log one `dispatch` line and end nothing; both guards reach the reporter's floor
and hold the post there; the post follows its living reporter with no report and keeps a dead one's
last point. Row (A3) replays round 2 (t=500.77-654.90, Player.log 28858..39761): ten reports on two
reporters and two storeys are one post with one dispatch, the guards' goals follow every floor
change with one travel restart each, the post holds through every gap up to 27.24 s, and it is
released once, by the `BlacksiteResponsePolicy.PostQuietSeconds` quiet window (`response ended:
area checked; return to rendezvous.` for both guards).

The `Backup` group (`RunNative.ps1 -Check Backup`, #1271) runs `DutyChecks.RunBackup`, which bakes
the navigator fixture's floor and soldier and runs only the response rows on the mission fixture:
`PlayerKnowledgeChecks`, then `BackupChecks`. These rows sit behind `NavigatorChecks` on the All
path, which since #1788 W3-S2 runs past #1206's ride row to `PASS Blacksite native checks (All)`;
this group runs them alone. It
prints `PASS focused Backup` only when (h) passes. The group then runs
`BlacksiteDutyChecks.RunGuardPostFloor` and `BlacksiteClaimChecks.RunHeldThroughWalk`.

`PASS #1305 S guard post floor` (#1305 S, R2) bakes its own 6 m floor square under a hover ship whose
deck is 6 m above the rope foot, and publishes by hand what the touchdown seal publishes (rendezvous
at the foot, the exit at the step-off 2 m from it, egress slots, hover, rope foot). The square has no reachable ground on the
patrol loop's 5, 8 and 11 m candidate rings (a 3 m island west of it is cut off by a 2 m gap), so the
loop is one projected post (`rendezvousProjected`), and a
squadmate stands on it (`source=held`). A guard on the rope half way down, not aboard, is posted -
by `GuardPatrolPoint` and by his planned Guard order - on the foot floor (within 0.5 m of the foot's
height), with a complete route from the foot and more than `MinDestinationChange` from his body.
The same guard standing on the floor is posted at his ground slot, not his feet. With his published
slot on the 6 m deck, over the gap (no floor within reach) or on the island (a Partial path from the
plan exit), he is posted on the foot floor - the slot taken down to the floor, the plan exit, the
exit's Partial path's last corner - more than 0.5 m from the raw slot and with the same floor, route
and body tests. Standing on each of these four posts and asked again, he gets the same point
(within 0.1 m): the post is routed from the plan exit and never reads his body, so it does not flip
to the exit and back. On a base without #1305 S the rope guard's post is his body, 3 m above the
floor; before #1305 S (1b) the deck and gap slots were returned raw, and at a345366a a guard
standing on his slot was sent to the exit.

#1283 S6 adds five rows at the end of `BackupChecks`, each printing its own `PASS`.
`SavedStandClearsRefusal`: the operator, 25 m off on the entrance floor, has a witness stand upstairs
published over the ramp; with the ramp severed the witness steps 1 m and the stand is refused from
afar; back within the 0.35 m cache `SavedApproach` serves the saved stand, and that hit must reset
`_lastApproachRefusal` to `none`, so `StandRefusedFromAfar` is false. `EscortFallThroughLeavesHolder`:
an escort (member 0) with a Carrier focus on a route-less holder (member 1, standing on the only search
node) whose witness stands off the navmesh finds no ring slot and falls through to the squad route
under its own storey lead. The holder's `_planningBlocked` entry stays empty, the escort's goal is not a
hold at its feet, and the escort carries no `NoReachableCandidate`, also when re-planned on its live
search leg. `EscortFallThroughSkipsHolderLead` repeats it with the holder as member 0 and the escort as
member 1: a Carrier focus never elects its holder as the storey lead.
`OperatorRefusedFromAfarTakesSquadOrder`: the operator's witness stands off the navmesh; refused 36 m
off, the operator takes the squad's search, not the pickup leg's hold at its feet, with no
`NoReachableCandidate` and no probe charged, while refused 5 m off it keeps that hold, the cause and a
charged probe. `PublishedStandOperatorApproaches` (the native half of the headless A2 row): refused
from afar the operator searches; once the witness steps onto the entrance floor 14 m away the
published stand resets the refusal to `none`, the operator's order is the pickup leg to that stand
under its custody profile, and an escort in its world resolves Carrier focus again.
Since #1293 R1 each of these rows also seeds the witness's `Live` world row at the record's position
(what the director's pass publishes from his transform, `World.Live(950, null, Witness, at, false,
now)`) wherever the row puts the record, and forgets it when the row clears the record: with no
`Live` row `TryPickupApproach` has no stand at all.

#874 S7.6 adds the elevator-only scenario the 2026-09-09 run needed. With the reported point on
the thirty-metre storey and the guard on the entrance floor, the response must issue the reported
floor anchor (`reason=FloorAnchor`, an ordinary `SearchLastKnown` destination) instead of spending
its bounded alternatives on a storey it cannot reach; the line is logged once per goal change, the goal clears the
native mineshaft task's own four-metre vertical gate, and the car's link (#1293 R4, replacing S6.5b's
`ResolveTargetFloor`), asked through `TryCreateNativeMineshaftTask` with that goal against a fixture car
whose two landings sit on the two storeys, takes the guard from the top landing to the bottom one. The
row answers the guard's `TryGetMission` with the fixture's mission for that one question, because the
link's lane lives in the mission broker. The counter-case is asserted beside it: an off-storey floor the guard CAN walk to
(the six-metre ramp) keeps its separately reserved support slot. The re-measurement gate the plan
asked for is the last part: a guard standing ON the thirty-metre storey still resolves an ordinary
standing point and advances past travel, so the floor-node fallback is unchanged. The threshold
itself is pinned as a pure function (`BlacksiteResponsePolicy.OffStorey`, four metres), and the
entrance-hold scenario now carries five unreachable nodes on the reported storey, which is what
proves the node loop leaves the hold its route query.

#874 S9.5 adds three anchor-evidence scenarios and two colliders (a physical-only ledge fifteen
metres clear of every baked box, so nothing within the response's own three-metre sample radius
carries a mesh, and a 0.9 m step beside the floor). A reporter 1.8 m above that ledge - inside the
1.96 m body capsule and well above the 1.25 m same-storey tolerance - must anchor on the ledge
through `floorSource=supportingGround` rather than adopting the raw airborne height, and the
dispatch line must carry `floorSource=`. Three reports on one storey at 0, 2.6 and 2.9 metres, each
step above the 2.5 m anchor tolerance and below the 3 m material floor change exactly as the run's
-182.1 -> -181.3 -> -179.8 walk was, must leave the anchor where the first report resolved it and
must not log `travel restarted`. A reporter whose navigator holds a last good navmesh position
1.5 m away and 0.9 m below its transform must publish that position (`floorSource=lastGoodNav`),
while a last good position eleven metres away must not move the report at all.

`BlacksiteJobLifecycleRegression` covers the same rules as pure policy: reported-floor tolerance
against the March/Payload heights (-213.3 upstairs versus -219.5 at the entrance), the material
floor-change rule, monotonic backup phases, per-phase attempts on the duty board, and the idle
choice table.

Gameplay acceptance: take damage on an upper facility floor with both guards at the rendezvous and
confirm they route up the stairs to a usable firing position, that the cart operator is never one
of them, and that helpers around a pushing operator hold useful positions instead of hopping.
Capture [UAT][Backup], [UAT][Autonomy], [UAT][Job] and [UAT][Objective] alongside the clip.


## Hygrodere and crawler reciprocity (#900)

`MonsterReciprocityChecks.cs` exercises the compiled Company lease (`BlacksiteVanillaMonsters`; #1293 R5
folded the crawler's registry adapter into it) on installed native
`BlobAI.RaycastCollisionWithPlayers`, `CrawlerAI.Update` and `CrawlerAI.DoAIInterval`, with
real Unity colliders and a baked indoor floor. Fixture subclasses allow native components in
the editor. Startup/network dispatch, final health delivery, the member's combat entry
(`NotifyAttackedByEnemy`), its acquire warning (`NoteAdapterAcquireServer`) and player perception
inputs are isolated; production eligibility, ray geometry, fractional damage, path search,
the bite clocks and native strategy patches execute unchanged.

Coverage includes duplicate body colliders, same-frame damage rejection, three accumulated
35-damage contacts (#1293 R5: each through `ApplyVanillaMonsterDamage`, so 105 raw is four units
with 5 raw left in the member's one `_monsterDamageRemainder`), safe/angered taming, native stun
boundary, client/death/disable/reset,
wall and floor separation, an indoor slime's way out (#1305 H: the member standing in the live disc
asks its own motion owner for one goal outside the footprint, issuer `order:HazardEscape`, and a
tamed slime raises nothing); for the crawler's contact row (`Contact`):
native player priority, separate worlds and an occluded contact refuse the bite before it arms
its hold or takes a lease, a valid contact bites ONCE through `ApplyVanillaMonsterDamage` (50 raw =
force 2) and restarts the native bite clock, its own 0.77 s `NextHit` hold refuses a second bite on
anyone and survives release and reacquisition, the native 0.65 s clock and a stun gate it, the
lease's first acquire opens the crawler's chase housekeeping, a casualty hands the lease to the
teammate it sees with a fresh bite clock, and native movement/strategy restoration.

Gameplay acceptance: on host and client, lead two soldiers into a crawler encounter, reveal
a nearby player during a bite, then kill or stun its target. Confirm coherent pursuit and
single bites without rapid arm/release loops. Walk soldiers into a Hygrodere, tame it with
a boombox, and anger it again; confirm avoidance, contact damage and no rifle/grenade waste.
Capture Monster, Hit and Hazard logs. These slime/crawler scenarios do not exercise snare
flea or Coil-Head interactions; the separate roster checks below cover them.


The native runner also loads `VanillaRosterChecks.cs` for #903. It applies the production
Harmony patches to the installed monster methods (#1293 R5: and requires the strategy gate on
`CrawlerAI` and `NutcrackerEnemyAI` `Update`/`DoAIInterval` and the lease's after-Update postfix on
the Nutcracker, the classes folded into the lease), executes the native Coil-Head Update and
checks soldier/player observation, walls, facing, stun, remote observer registration, native
cooldown ownership, spider/butler/barber damage and presentation clocks, giant grip/bite/stun
rescue, dog lunge capture, bracken execution, flea blindness and native hurt rescue. It checks
fixed victims, duplicate contacts, client damage rejection and round/disable cleanup against
the compiled Release assembly. Actual health delivery and network startup are fixture
boundaries; core interaction methods are not substituted. Native prefab startup callbacks
that require an entire game scene are isolated in fixture subclasses. Visual host/client
animation alignment still requires in-game verification. #1283 S7a: the fixture's members are
configured, and one row un-configures and seats member A (the stowed rider's state) and requires
`Living` and `SoldierSees` to refuse it, then `Living` to accept it once configured again. The
physical Coil-Head encounter (`RunPhysicalCoilEncounter`, `-Check Combat`) adds, right after its
real kill, a row that resets the living second member to a default (un-configured) spawn state,
seats it, and drives the production `HitEnemy` with the lethal raw as its force: `isEnemyDead`,
`_deadHandled` and the spawn state must be unchanged. #1293 R5 adds two rows to the same encounter:
`R5 A1b COIL_WATCHED_FROZEN` (a squadmate's gaze holds the coil natively frozen against a member's
back for 2 s of real frames, drift under 0.1 m, no damage) and `R5 A1a COIL_UNWATCHED_KILLS` (a
player in another enemy's grip faces the coil - the old mod observer counted him, vanilla's
`PlayerIsTargetable` does not - and the moving coil kills the member whose back it reaches within
1.0 s of first contact, with one `[UAT][Hit] source=<coil type>` line). `HitContractChecks` row (d)
pins the same gate with a player camera on the coil. After the round reset the encounter adds
`R5 CAPTURE_KILL_HANDOFF_SAFE`: two fresh members held by two Brackens past the neck snap, the first
victim's Thumper lease beside a free teammate; one production `UpdateRuntime` kills the first through
the real `HitEnemy` -> spawn state -> `KillEnemy` -> `NotifySoldierUnavailable` chain inside
`TickCaptures`, and nothing may escape, the Thumper must pass to the teammate and the second capture
must still kill its member in that pass (b63f471f threw `InvalidOperationException` here). Then
`R5 RELEASE_GONE_MEMBER_LOWERS_GUN`: the strategy gate releasing a Nutcracker whose leased member is
gone (null) lowers its gun on the host.

#874 Plan F adds one block (PASS line `#874 Plan F one committed rescuer`): three registered baton
members around a bracken capture drive the production `TryGetRescueContact`. Only the member
closest to the victim gets the captor, whichever member asks first. It keeps the capture when the
other member walks closer. When it dies, the other member takes over. `EndCapture` leaves nobody
with a rescue contact.

#874 N7 (decision 2) adds `RifleGuardChecks.cs`, run by `-Check Combat` right after the roster block
(PASS line `PASS rifle guards (#874 N7)`). One production rifle guard, one production squadmate with
its solid torso capsule and a `FixtureDog` with a box body stand on their own baked floor around
(880, 0, 880); the capture record is written into `BlacksiteVanillaMonsters.Captures` as a `DogGrab`.
Sight, the lane cast, the cover search and every round's raycast are real physics; since #1293 R1
sight is the member's own perception pass (`PerceiveServer`) over a fixture-owned squad table, run
before every think and engage, and `NEAR_THREAT` seeds the dog as a `Saw` row 2 s old. Rows:
`CAPTOR_CLEAR` - the squadmate is held 1.8 m beside the guard's line and the guard fires at the dog, no
`holdFire=ally-attached`, every round an `Enemy` impact; `CAPTOR_BETWEEN` - the squadmate is held on
every line to the dog, the guard holds under `FriendlyLane` with `holdFire=ally-attached`, moves on
the first due search (no lane grace) to a spot whose whole flight clears the squadmate's capsule by
more than its radius plus the lane radius, and fires from there with no `FriendlySuppressed` round;
`ROUND_WITHHELD` - a dog body with a 0.26 m gap lets the 0.14 m lane cast clear on the dog while the
round flies through to the squadmate behind: at a captor the round is withheld (no tracer, no
magazine), and the same shot at a non-captor is fired and lands `FriendlySuppressed` (the control);
`NEAR_THREAT` - outside, blind to a dog 9 m away behind a 2.6 m wall, the guard reports `LostSight`
(not `Acquiring`), moves only to a spot with a line to the dog (the cover score alone picks the covered
one 3.3 m aside, which is blind), searches again at once on an early arrival, and fires within
`MaxAcquisitionRampSeconds + AimSettleSeconds` of arriving; a dog in sight 15 m out is shot rather
than approached. On the old code the first failing assertion of each row is: no round (the #1011 A3
hold), no move (lane grace), a spent `FriendlySuppressed` round, `Acquiring`, a blind destination, no
search before deadline + 1.45 s, and an OutOfRange walk. Boundaries: server identity, the squad
table (`TryGetWorld` answers with the fixture's table), the weapon
snapshot transport, the aim pose (`GetCombatAimReadiness` answers Ready), the fire animation, voice,
the navigator's hold and walk (destinations are recorded and the member is placed on
them), `HitEnemyOnLocalClient` (HP only), and the behaviour selection (round 1's guards were already
in Combat). Gunfire raises no squad alert since #1293 R1, so it is no longer a boundary. Whether a
guard's rounds save a grabbed squadmate inside the 0.65 s grace is a playtest
check.

#874 N8 (decision 7) adds `VanillaRosterChecks.RunOldBirdEncounter`, run by `-Check Combat` right
after the roster block (PASS line `#874 N8 Old Bird`). It replaces the #874 WP F rule "never targeted
or fought; soldiers neither fight nor back away". One squad of three production members (one baton,
two rifles) and one rifle of a second squad stand on its own baked floor around (820, 0, 820) with a
`FixtureRadMech` stand-in 8 m ahead. Rows: the class is refused but not weapons-excluded and carries
the 20 m / 100 degree evade band; the baton member gets the evade from `SoldierReaction` and
`TickMonsterReaction` sends it to an `order:MonsterRetreat` goal farther from the Old Bird, with no
weapon target, no order and no draw; with its warning open the rifle's acquisition takes, from the
squad table, an attackable crawler that stands farther away than the Old Bird while its eyes hold
both, and a crawler selected while the Old
Bird is held takes the rifle off it; the rifle's own perception pass puts the Old Bird in the squad
table and its acquisition takes it, `BeginFiring` commits
exactly two bursts (the second stays a valid target while in flight), after which `IsValidEnemy`,
`CanConsiderEnemy` and the squad pass's monster reaction turn it away while its perception pass keeps the Old Bird
as a `Saw` row and the acquisition takes nothing, and six futile rounds do not give it up; with the Old Bird associated to the rifle out of
reach, `NotifyRadMechStomp` still damages the baton member under the foot and closes the warning of
every squad with a member in reach, so the unfired squadmate rifle and the other squad's rifle both
evade; the monster registry's round reset reopens the budget. Boundaries: server identity, the
stand-in's NGO id and spawned flag, `IsVerifiedVisibleThreatConsumer` answered true for the stand-in
alone (it is exact-type), the retreat goal captured rather than walked, the fire animation and weapon
snapshot transport, `HitEnemy` counted, and the registry's `CollectSoldiers` (stubbed by
`PrepareFixture`) answered with the fixture's members. Whether soldiers visibly run from a live Old
Bird is a playtest check.

#1293 R1 puts the monster fixtures on the squad table. `VanillaRosterChecks`' keeper-track block
(`PASS #1262 P4 keeper-track`) holds the forest keeper as ONE `Saw` row, written as both members'
own sightings: a baton whose table holds that row inside `ThreatRadius` does not pre-draw (the
control, the same row with a stunnable monster, does), the baton's acquisition takes no target from
it and the rifle's takes the keeper. The director's per-member keeper track, its "director alone"
row and the exact-contact `refusedUnattackable` row are gone with the methods they called.
`HitContractChecks` (i) (`PASS #1233 S6 engagement gate`) adds "sighted" assertions to the
camouflaged, noDetect, distant and reachable rows: the member's own perception pass writes the
stranger as a `Saw` Monster row his eyes hold - knowledge without a target - while the gate and the
acquisition still refuse the unengageable ones; the deleted `FindVisibleEnemy` assertions are
replaced by these and by the existing `TryFindCombatTarget` ones. `CoilWatchFireChecks` answers
`TryGetWorld` with the fixture director's table, runs each member's `PerceiveServer` on a 0.1 s
clock with `PerceptionSlot` set to the member index, stands the squad's share of the spider in as a
hunter squadmate's `Saw` row, clears the watcher's sight bit on that row for "out of sight past the
grace", and reads `IsAware` from the table; `UpdateDrivePerceptionServer` and the gunfire report are
no longer patched. `MonsterReciprocityChecks` drives the slime through the squad table's Hazard row
and the member's `ObserveHazardRowsServer` (#1305 H). Distinct NetworkObjectIds keep subjects that share a table apart (the
HitContract strangers from 12330, the Old Bird crawler 8802, the keeper 8803).


## Player body separation (#874 S2.2)

`BodySeparationChecks.cs` runs last in the native fixture. The editor project's own collision
matrix lets every layer collide with every layer, so the scenario first applies the installed
game's shipped matrix (the 32-row `m_LayerCollisionMatrix` read out of
`Lethal Company_Data/globalgamemanagers`) and restores it afterwards; Player x Enemies and
Player x EnemiesNotRendered are asserted enabled and Player x Player disabled as a reproduction
sanity check. It instantiates the actual `BlacksiteSoldierVanilla` prefab from the contracts
bundle, binds the authored rig and runs the production `EnsureSoldierHitDetection` and
`EnsureSoldierBodyCollision`, then walks a `FixturePlayer` whose `CharacterController` carries
PlayerControllerB's own dimensions (radius 0.4, standing height 2.5, centre 1.28) into it at
4.5 m/s. Three probes are recorded: the shipped trigger-only capsule (the player walks through),
the vanilla push formula from PlayerControllerB's Update with force 3 over 1.5 m (still walks
through, because the push is a movement force and not a stop), and the dedicated solid capsule
(the player stops at least the radii sum minus skin width short and never crosses the soldier's
centre plane). A player spawned inside a soldier recovers by its own `Move`, never a teleport.
Further scenarios cover a 1.3 m doorway in sequence and with both bodies approaching together,
six NavMeshAgent soldiers with live body capsules routing over a three-step stair and finishing
on the upper floor, two deliberately overlapped bodies that neither move nor own a rigidbody,
a six-soldier roster where the native shotgun's ten-slot Enemies sweep still spends exactly six
slots on damage receivers, a shovel-style sweep that still reaches a trigger capsule, no soldier
body visible to `collidersAndRoomMaskAndDefault`, a doorway-equivalent `~0` box with triggers
ignored where the only soldier collider it can see is recognised by `BlacksiteBodyCollision.IsBody`
(so the ship's departure gate keeps its pre-change verdict) while a player controller in the same
box is not, and boarding, capture, consumption, death and
un-boarding driving body presence identically with and without server authority. Frames do not
elapse inside an `-executeMethod` run, so movement is stepped by hand; `PlayerControllerB.Update`
is not reachable headless, so its enemy-push formula is re-executed rather than substituted.
The live collision matrix, real multiplayer peers and monster grabs still need an in-game pass.

## Attack recovery, cadence and the impact cue (#874 S2.3)

`WeaponAudioChecks.cs` runs from `HandoffChecks.cs` and emits
`PASS weapon and baton audio routing (#929)`. It needs no bundle. It drives the compiled
`BlacksiteAudioPolicy` and `ContractSpatialAudio` directly, by reflection, so an unchanged tree
reports a failed assertion naming the missing member rather than throwing. Four groups:

- the derivation itself: the real `BuildCarryFalloffCurve` is evaluated at the 2 m reference for a
  15 m and an 8 m source and must read the documented 0.4275 and 0.3000, and
  `BlacksiteAudioPolicy.BatonCueVolume` and `BatonLoopVolume` are recomputed from those curve values
  against Unity's own Linear rolloff and must match. The gains are pinned to the curve, not to
  literals, so a change to the shared carry shape fails here rather than silently re-tuning the
  baton;
- the weapon range: `ResolveWeaponMaxDistance` floors at the 36 m Whistleblower voice precedent,
  keeps that floor against a shorter vanilla gun and takes a longer one;
- the profile on a weapon source: Custom rolloff, the derived max distance, `minDistance` 2 and full
  3D, a propagation driver returned, the source ending on exactly the group the resolver found, and
  the reverb send switched on even when the object already carried an `OccludeAudio` with
  `useReverb` false;
- the shot gain: a quiet (-12 dBFS), a hot (0 dBFS) and an already-at-ceiling (-1 dBFS) clip each go
  through `NormalizedShot`, and the result must peak at -1.0 dBFS and never above it, keep the
  source channel count, rate and sample count, be cached rather than rebuilt per shot, and a null
  clip must be a no-op.

Two fixture boundaries, both reported in the PASS line as findings rather than hidden. A headless run
has no `SoundManager` and no `AudioMixer` asset, so `ResolveMixerGroup` returns null and the routing
assertion is "the source ends on exactly the group the resolver found"; and a headless editor refuses
`AddComponent<OccludeAudio>` on the patched `Assembly-CSharp` copy ("Script OccludeAudio has not
finished compilation yet"), so the reverb send is asserted where the component exists and left to a
live check where it does not. Production is null-safe on exactly that. How loud "loud enough" is, and
how much reverb reads as facility reverb, are live questions this fixture does not answer.

### The storage lockers (#943 S11 U5)

`WeaponAudioChecks.cs` carries a second, separately reported group for the ship's storage lockers.
Its assertions are parked in `BlacksiteWeaponAudioChecks.LockerFailures` rather than thrown, and
`CargoDeckChecks.cs` collects them, so one native run reports both halves of #943 instead of only
whichever check ran first. It builds a fixture-owned `StartOfRound` whose `elevatorTransform`
carries a crew-ship `StorageCloset` serialized the way vanilla serializes an
`AnimatedObjectTrigger` (`boolTrueAudios`/`boolFalseAudios`), plus a distinct `openingHangarDoorAudio`
the production code must never reach for, and then drives the compiled
`BlacksiteShipController.TryResolveLockerClips` and `ConfigureLockerAudio` against the shipped ship
prefab's own locker animators. It asserts that the clips come from that closet and that neither
direction is the hangar door, that open and close are different clips, that with no crew closet
reachable the result is silence rather than the hangar door, that there is one `AudioSource` per
locker parented under that locker rather than one on the ship root, that each is fully 3D with the
1 m near field and a range equal to the prefab's own `CargoBounds` length read back off the bundle,
that each ends on exactly the group the resolver found and never carries the hangar clip or fires on
awake, and that `LockerCueVolume` is the equal-presentation value recomputed from the shared carry
curve against Unity's Linear rolloff and clamped at the engine's 1.0 ceiling. The mixer group is the
same headless boundary as above and is reported as a finding.

## The winched cache stands on the deck (#943 S11 U5)

`RunNative.ps1` includes `CargoDeckChecks.cs`, which runs from `HandoffChecks.cs` immediately after
`WeaponAudioChecks.cs` and prints `PASS cargo deck anchor and locker audio (#943 S11 U5)`. It needs
both `-blacksiteBundlePath` and `-contractsBundlePath`: it measures the crate footprint from the
shipped `BlacksiteCargoCrate` prefab's own solid colliders and instantiates the shipped
`BlacksiteShip` prefab far from every other fixture actor, unrotated.

It first records what the prefab carries: every authored anchor in ship-local space, the
`CargoBounds` trigger's centre and size, and the `StorageCloset` renderer bounds. Then it sweeps the
whole interior in 25 mm steps and keeps every standing point that has the ship's own floor under it,
holds the whole crate box clear of every ship collider, keeps its footprint inside `CargoBounds` and
clears every reserved cell - the rack shelves, the closet, `CartStorage`, the drone and apparatus
slots, both deployment columns, the aisle-to-door passage and the door swing - at the production
layout's own clearances. The admissible map, the per-column free bands and the chosen point are all
logged (`S943_ANCHOR`, `S943_INTERIOR`, `S943_CLOSET`, `S943_COLUMN`, `S943_CHOICE`, `S943_MARGIN`),
which is where the constant beside `BlacksiteShipController.CargoDeckLocal` comes from: the deck
point with the best min(clearance from the nearest reserved cell, distance to the edge of its own
free region).

It then requires the production constant to stand in what was measured: `EnsureCargoDeck` creates
exactly one anchor, resolves to the same one twice, and stands exactly on the constant; the crate box
there overlaps no ship collider; the footprint clears each `CargoSlot`, the closet, `CartStorage`,
the passage and the door swing by name; the whole footprint lies inside `CargoBounds`; and the point
is at least 0.1 m from the edge of its own free rectangle on all four sides, so a future prefab edit
of a few centimetres fails here rather than quietly moving the cache back into furniture. An
unchanged tree has no `CargoDeckLocal` and no `EnsureCargoDeck`, so it reports one named assertion
about `CargoAnchor(0, Loot)` = `CargoSlot0` rather than throwing a reflection exception.

Fixture boundaries: the sweep runs on the prefab with identity rotation on flat ground, while the
landed hull banks with the terrain - the anchor is ship-local, so it banks with it. Whether the cache
reads as "on the deck" to a player standing in the door is a live question; what is measured here is
clearance, footing and the passage.

## Rifle fire while moving (#1219 F2)

`RunNative.ps1 -Check MovingRifle` runs `MovingRifleChecks.cs`: a real rifleman, MX16A4 model,
animator and NavMeshAgent against a laterally moving target, for 30 seconds at each of 30/60/120 FPS.
Every released shot must be at 8–12 m; at least 30% must leave a body that moved on that frame.
Full-run and common-shot-prefix accuracy must both stay within ten percentage points of C.

Use explicit Debug `-CompanyAssembly`/`-CoreAssembly`, external `-ProjectDirectory`, and all four
bundle arguments: `-ShipBundlePath`, `-ContractsBundlePath`, `-EquipmentBundlePath`, `-F2WeaponBundlePath`.
First run C with `-F2Baseline -F2EvidencePath`; then run the candidate with that record in
`-F2BaselineEvidence` and a separate `-F2EvidencePath`. The fixture rejects missing/empty FPS records
before candidate setup. A zero-shot baseline cannot pass. Keep each run's Unity log and evidence;
the adjacent `-uat.log` contains production movement, shot and gait traces.

Unity advances the real frames, animator and navigation. `AlwaysAnimate` keeps headless IK active.
The fixture enters production Update statements for the unspawned actor; network identity/transport,
voice/squad fan-out and target damage receipt are fixture boundaries. Acquisition, aim, friendly-lane,
muzzle/grip, movement and shot-resolution gates are not bypassed. Since #1293 R1 each rate gets a
fixture-owned squad table and slot 0, and the fixture runs the director's perception pass for a squad
of one every `BlacksiteSightPolicy.VisualTickSeconds`: `PerceiveServer`, then `World.Expire`, then
`RequestDecision(World)` when `ChangeCount` moves. The row records 0 shots on base
9b529e1b and on R1 alike (`FixtureDog` is disabled and `ContactEngageable` refuses
`!isActiveAndEnabled`), so it cannot prove moving fire until that boundary is fixed. This proves no
live visual or peer network behaviour.

`-Check Continuity` runs the controller's movement-lifecycle rows without waiting for the full
Handoff group. They retain a bounded step through repeated memory-expired thinks, restore the
previous stopping policy on completion/stand-down/reset, retain contact memory while disabled,
and call real network despawn with a committed rifle step to reject navigator resurrection. Since
#1293 R1 the contact memory is the engaged row of a fixture-owned squad table (`TryGetWorld` is the
boundary, slot 0): a sighting is `World.Saw` plus `SelectTarget`, the rows read `row.Position`,
`MemberSawAt` and `HoldsTargetRow`, and memory expiry is the table's `Expire` run
`MemorySeconds` (14 s) plus 1 s ahead.

## Rifle fire at close range (#1788 W2-S1)

`RunNative.ps1 -Check CloseRifle` runs `CloseRifleChecks.cs`: the production RearGuard (member 5)
and Rifleman (member 3), each with the real prefab, animator and MX16A4 model, against a target that
closes from 3 m to 1.8 m and then holds, at 30, 60 and 120 FPS (six rows). It needs
`-ContractsBundlePath`, `-EquipmentBundlePath` and `-F2WeaponBundlePath` (the MX16A4 armorybundle);
`-CloseRifleEvidencePath` optionally routes the per-frame CSVs, the summary JSON and a copy of the
Unity log (default: the project directory).

A row passes only if the soldier reaches Firing and releases a round within 2.0 s of acquisition, at
least one round is released at <= 2.0 m root to root and resolved as an Enemy impact, and the
100000-HP target is still alive. Base e72e5d57 is red on all six rows (0 rounds); the fix is green
(5-6 rounds per row, all Enemy at 1.8 m). The row proves the aim gate and the authoritative round
start at the rifle grip; it does not prove tracer or muzzle-flash presentation or any live peer.

### Fire while backing away (#1788 W3-S1, `TOO_CLOSE_FIRE`)

After the six rows, the same group runs three more on the production Rifleman (member 3) at 30, 60
and 120 FPS, with the same real prefab, animator, rendered MX16A4, perception pass and
`PresentAuthoritativeShot`/`CommitReposition` postfixes (the build is shared with the rows above).
The fixture differs on purpose, in three ways.

Placement: the enemy is placed ONCE at a fixed WORLD point 2.8 m ahead of the soldier's start (inside
`TooClose`'s 3.5 m, at the same sight height) and re-pinned to that point every frame, never
`soldier.position + offset`, so the soldier can really back away from it (the 2 s rows above move the
target with him and are unchanged). The ground gives about 35 m of navmesh behind the soldier.

Type and lease: the enemy is a `FixtureMasked` (the Masked class `RunNative.ps1` already generates), not
the dog. Combat keeps a monster selected only while `BlacksiteSoldierAI.ContactEngageable` holds: the
immediate-attacker window, a pursuit lease or capture (`BlacksiteVanillaMonsters.Hunts`), the adapter
registry, or the monster's native reach. A dog is never leased in production and reaches 3 m, so with a
dog the soldier drops the contact as soon as his backpedal crosses 3.0 m and never fires (the first
version of this row, run on base 1be98756, read rounds=0 for that reason, not for a sight or lane gate).
The live case is a Masked that leased the member, so the row leases the Masked through the production
ledger: `BlacksiteVanillaMonsters.ApplyEvent(enemy, soldier, Event.Acquire)` (Attacks.cs:490-505), the
call every client peer makes on the host's Acquire event, stands in for the Masked's own sight acquisition
(`UpdateRuntime` is not ticked here). `Acquire` itself is not called: its `ReactToAcquisition` ends in
`NotifyAttackedByEnemy`, which would make the Masked the immediate attacker, and that rule (with its
close-contact hold) is the other branch. The lease is released through the same `ApplyEvent` when the row
ends. The Masked's own lifecycle methods are skipped like the dog's, and its body, collider and 100000 HP
are the dog fixture's, so the target is attackable and cannot die.

No readiness, aim, lane, LOS or navigation method is stubbed and `NotifyImmediateAttacker` is never
called: production code decides to move and to fire.

Preconditions: every frame the row reads `ContactEngageable(enemy)`, `BlacksiteVanillaMonsters.Hunts(enemy)`
and the controller's `IsImmediateAttacker(enemy)` (the CSV columns `contactEngageable`, `hunts`,
`immediateAttacker`). If the enemy ever becomes an immediate attacker, or ever stops being engageable or
hunting, the row is a fixture fault, not a verdict: after all three rows have finished and written their
evidence, `Run` throws `TOO_CLOSE_FIRE fps=<n>: fixture precondition: ...` (first and alone, before any
behaviour failure), so a fixture fault can never read as a pass or as "no round during the backpedal".

Each authoritative round is sampled inside the `PresentAuthoritativeShot` postfix, not on the next
frame: time since acquisition (`_acquisition.Target` is the enemy, as in the 2 s rows), impact kind,
`IsRepositionActive`, `_lastMovementReason`, the agent's planar speed, the velocity z in the soldier
root's local frame (backward is below 0), `agent.speed` (commanded), `CurrentState` and the distance. A
row passes when at least one round resolves Enemy while `IsRepositionActive` is true, the movement
reason is `TooClose`, local velocity z is below 0, planar speed is above 0.5 m/s and the round is
released within 2.5 s of acquisition, and the run observed a `TooClose` `CommitReposition`. A failing
row throws `TOO_CLOSE_FIRE fps=<n>: no Enemy round during the active TooClose backpedal within 2.5 s of
acquisition; (...)`, followed by the commit and step-end times, `engageableLost t=` (the first frame the
contact stopped being engageable after acquisition, or never), `immediateAttacker=` (ever true), every
round's t/impact/active/reason/vz/speed and the decision reasons seen; the passing line is
`PASS TOO_CLOSE_FIRE fps=<n> (acquired, commit, stepEnd, first moving round, speed, vz, distance, ...)`.
All three rows always finish, and write their evidence, before any of them throws.

Evidence beside the other CloseRifle files: `close-rifle-tooclose-<fps>.csv` (one line per frame: `t`,
`sinceAcquisition`, `distanceToEnemy`, `fixtureDrift`, `contactEngageable`, `hunts`, `immediateAttacker`,
`isRepositionActive`, `commitThisFrame`, `lastMovementReason`, `currentState`, `lastFireReadiness`,
`aimSettleUntil`, `slowsForFiring`, `agentSpeed`, `planarSpeed`, `localVx`, `localVz`, `poseWeight`,
`aiming`, `aimReadiness`, `bodyAngle`, `rifleAngle`, `magazine`, `releasedShots`, `tooCloseFiringWalk`,
`roundImpacts`), written even when the verdict fails, and a `tooClose` array in
`close-rifle-summary.json`. `tooCloseFiringWalk` is read by reflection from a controller field of that
name when the build has one and is blank otherwise; it is evidence only, no verdict reads it. The live
W2-S1 log (stationary first round, 0.00 m/s, `moveReason=TooClose`) is the expected base shape.

## Baton cadence and authored hit windows (#1219 F2)

`MeleeCadenceChecks.cs` runs last in `NativeChecks.Run`, or alone with `RunNative.ps1 -Check MeleeCadence`,
on the actual equipment bundle named by `-equipmentBundlePath` and the soldier prefab from `-contractsBundlePath`.
It builds one production actor, calls `UpdateEquipmentPresentation` to create the real baton
sockets, visual, holster and effects from the bundle, and then drives the compiled `EngageBaton`,
`TickServer`, `UpdateEquipmentPresentation`, `Animator.Update` and `TickBatonSweep` in that order,
every frame, on one fixture-owned server clock that `GetServerTime` returns.

Three things are measured rather than asserted from constants. First, every attack clip is traced
at 120 Hz in authored clip time. The arm chain from `hand_R` and the swept weapon head are compared
against `BatonReady`'s first frame. The recovery scan retains the 0.1-second wall-clock blend floor,
the 2.5 m/s head limit, 2 m/s joint limit and the actor's 300 deg/s turn limit.
`BlacksiteBatonPolicy.ReadyAt * BatonAnimatorSpeed` must match the first authored 30 fps frame at
or after the coherent leave point; wall-clock recovery is divided by the same speed as playback.
Second, the timeline is recorded per attempt: acquisition, turn completion, draw start and end,
swing start, hit window, accepted contact, return to Ready and the next swing. Third, the range at
which the authored arc actually crosses a 0.4 m contact capsule is scanned at 1.00/1.30/1.60 m and
at the policy's own stand-off, worst settle and gate before the cue contract is proved at the
stand-off. Since S2.1b those three policy distances are read from `BlacksiteCombatPolicy`, so this
fixture parks its contact where the close-in would actually settle rather than at a literal.

The assertions are that no blend runs across any authored sweep window, that the crossfade out
happens at the authored recovery point, that each attempt follows the previous swing's recovery
plus at most one 0.14-second think, that the impact cue plays exactly once on the host and exactly
once on a separate client-side peer effects component per accepted contact and never at windup,
that a swing connecting with nothing plays its windup cue and no impact cue, and that one
authoritative damage application accompanies each accepted contact.

Part D (#929) measures the shipped impact cue out of the bundle: mono, 48 kHz, starts within five
milliseconds at -35 dBFS, and within 0.05 s of its measured 0.850333 s. Part F (#1262 P6) loads the two
DLL-embedded draw and stow cues (`item_equip_ufx_3.wav` 0.857 s, `item_equip_ufx_2.wav` 0.750 s) through
the production `LoadEmbeddedWav` and asserts each decodes with a positive length within 0.05 s of its
own. It then asserts the cues themselves: one presented draw plays `item_equip_ufx_3` exactly once on
the host, re-presenting the same sequence does not replay it, the identical presentation with
`IsServerAuthority` toggled off and the soldier's `_batonEffects` swapped to a second, client-side
effects component plays it exactly once there (the cue is presentation-driven off the replicated
snapshot, so that toggle is what a client peer runs), and one presented stow plays `item_equip_ufx_2`
exactly once and never again on re-presentation. It then asserts both baton sources are on the facility
carry path: custom rolloff, their unchanged 15 m and 8 m ranges, and the derived 1.000 and 0.457 gains.
Part D fails against any pre-#929 sidecar (impact length 0.492 s against the expected 0.850 s); point
`-EquipmentBundlePath` at either.

Fixture boundaries, all deliberate: the headless run is one synchronous frame, so the server clock
and the animator step are fixture-driven and `FaceCombatPoint` is routed through the identical
`FaceCombatPointAtStep` with the fixture's delta because `Time.deltaTime` cannot advance.
`BatonImpactClientRpc` is intercepted and only its audio half, the weapon-side `Impact()` cue, is
delivered by hand to the host and peer effects, because an unspawned `NetworkBehaviour` cannot send.
The typed victim-flash payload is exercised separately by `BlacksiteHitContractChecks`. Player
damage application and combat eligibility are stubbed. Line of sight, the overlap sweep, the
occlusion casts and contact geometry are not: they run against real colliders. Locomotion is
absent on purpose - the contact is parked inside the attack gate, and `MeleeApproachChecks` owns
approach.

This scan is what found the S2.1 defect: a 0.4 m contact capsule at 1.00 m and 1.30 m was missed by
every swing while 1.60 m and 1.75 m connected, and S2.1's settle band was 1.15-1.60 m. S2.1b mapped
the whole envelope and moved the close-in out to meet it, so the same scan now reads
`1.000m=0hits/0swings 1.300m=0hits/0swings 1.600m=0hits/0swings 1.720m=2hits/2swings
2.070m=2hits/2swings 2.120m=2hits/2swings` - the first three because the policy refuses to swing
from inside the arc at all. Since S2.1r the arc does reach 1.000-1.600 m - the whole baton is swept,
not its head - so those three rows now record the policy refusing to swing there, not a whiff. See
"Melee connect envelope and the swept baton" below.

The #1219 F2 native run used `BatonAnimatorSpeed=1.25` and passed the focused group. Measured
wall-clock Ready times were **1.653/1.547/1.947 s**, with clip ends at **1.920/1.813/2.533 s**.
The unchanged authored hit windows are **0.900-1.033 / 0.800-0.933 / 0.967-1.100 clip seconds**
(frames 27-31 / 24-28 / 29-33). `S1219_BATONHIT` recorded confirmed hits for swings 0/1/2/0 at
**0.917/0.833/1.021/0.917 clip seconds**, all inside their window and in the attack animator state.
The stowed-weapon contact landed 2.100 s after acquisition, including the unchanged 1.233 s draw;
sustained attempts in this run arrived every 1.850 s. These are measured results, not fixed cadence
assertions. Network transport, sound quality and live visual acceptance remain outside this fixture.

## One lifecycle policy for body, equipment and combat (#874 S2.4)

`LifecycleChecks.cs` runs after body separation. It builds four actors from the actual
`BlacksiteSoldierVanilla` prefab - the rifle and baton loadouts (spawn-state Equipment 0 and 1,
baton assets from the equipment bundle) with and without server authority - binds the authored
rig, runs the production `EnsureSoldierHitDetection` and `EnsureSoldierBodyCollision`, and fills
the two renderer arrays vanilla's own `Start` fills so `EnableEnemyMesh(true)` is a real
antagonist writer. Every phase is ticked for ten frames through every actual per-frame
presentation writer in production order: `TryAttachHostedWeapon`, vanilla `EnableEnemyMesh(true)`,
`UpdateMuzzleLight`, `UpdateHelmetLightPose`, `UpdateEquipmentPresentation`,
`ApplyBoardedVisualState` from the replicated flag, and `ApplyLifecyclePresentation`. Nothing that
produced the defect is disabled.

Before boarding, an intentionally disabled muzzle-flash and weapon renderer make restoration
measurable. Boarding sets the replicated pose flag and requires a visible, hittable passenger
with combat disabled, `Incapacitated` hand ownership and zero aim weight. The rifle is stowed;
the baton remains on its hip. Un-boarding restores the applicable pre-board presentation
without enabling a renderer that was deliberately disabled.

Interrupted extraction exercises `CancelExtractionToRecoverDrive`. Capture keeps the carried
body visible without combat. A killed passenger stays a visible corpse after un-boarding;
consumption stays hidden. Late-joining actors whose rig and weapon attach after the boarded
flag must resolve the same passenger policy, never a floating gun or an invisible passenger.

Boundaries: the `-executeMethod` run elapses no frames, so phases are stepped by hand and server
time never advances; this editor cannot `AddComponent` the installed `ScanNodeProperties`, so the
authored node is rebuilt with a fixture subclass when the production `EnsureScanNode` hits that
boundary; the Y4NGZUpgrades weapon bridge is absent, so the hosted model it instantiates under the
weapon root is stood in with primitives the production rifle writer then owns; a `PlayerControllerB`
target is not constructible headless, so the retained contact is an enemy - since #1293 R1 the
controller's selection plus a `Saw` row in a fixture-owned squad table that `TryGetWorld` answers
only on the host path, as production does; and the single
replicated pose-flag write inside `CancelExtractionToRecoverDrive` is skipped because an unspawned
actor cannot write a `NetworkVariable`. On the client peer the aim point is unpublished, so its
pre-board aim weight is already zero. Real peers, live boarding and a monster grab in game are
still an acceptance pass.

The lifecycle success line covers the visible-passenger, restoration, corpse and consumption
contracts. The presentation-transition check separately measures rifle suppression throughout
boarding and its correctly seated return after un-boarding.

Gameplay acceptance: with host and one client, board soldiers while a player is nearby.
Both peers must see the passengers aboard, with no firing, aiming or floating weapon left
at the boarding point. Interrupt extraction and confirm normal presentation resumes.
Exercise a monster grab, consumption and a client joining while a soldier is already aboard.

## Presentation transitions (#874 S3.3)

`LifecycleChecks.cs` continues into `RunPresentation` after the late-join case, on six more actors
built the same way: rifle and baton on host and client, plus two late joiners whose rig and hosted
weapon attach on later frames. Each runs one production presentation pass per simulated frame
(`TryAttachHostedWeapon`, `UpdateMuzzleLight`, `UpdateHelmetLightPose`,
`UpdateEquipmentPresentation`, `DriveAimPose`, `ApplyLifecyclePresentation`), then
`Animator.Update`, then the carried-item writer on the solved skeleton, and records hand ownership,
every weapon-root renderer, the hosted model, the `Carry` layer state, the item's speed and the
hands' per-frame travel. Cargo goes through the production `BlacksiteCarryPresentation.Bind` on the
authored `BlacksiteHardDriveCarryAnchor` with a `FixtureCargo` `GrabbableObject` and the production
`BeginRelease`/`AdvanceRelease`; `HasOccupiedCargoHands` is flipped with a Harmony prefix as the
pose probe does. Asserted: the item sits on the anchor from the bound frame and follows it when the
actor moves; it leaves at 6.00 m/s and reaches its target; **no frame draws the weapon-root
renderers or the hosted model while the `Carry` layer is still in a carry state or the item is
still on the hand pose**; the rifle returns no earlier than the layer frees the arms; the rope swap
hides the weapon for the whole traversal, keeps a baton stowed on its hip socket with its holster
drawn, restores the named Aim layer and re-shows the rifle only after its handback; a world ladder
holds `Traversal` ownership and the `Traversing` lifecycle state with no controller swap; the
replicated dead flag alone reaches `Incapacitated` on its own frame with no drawn weapon on either
peer and `HandleDeadState` releases the hosted model; un-boarding and interrupted extraction show
the model only within 0.02 m of its seated distance from the right palm; and Signal and Radio are
both refused under `Cargo`, `Releasing`, `Traversal` and `Incapacitated` ownership, with a gesture
accepted a frame earlier cleared rather than latched. `EquipmentLifecycleChecks.cs` adds, to its 20
bidirectional swaps, that a hidden hosted model stays hidden and parented and a drawn holster stays
drawn across every animator rebind. Hand travel is measured and logged, never asserted: the support
blend that owns it is S3.2's. Its PASS line starts `PASS presentation transitions (#874 S3.3):` and
the per-actor `S33` lines carry the measured frame numbers.

Before the change, a sweep of these assertions on the unchanged tree reported, identically on host,
client and both late joiners: `rifle host cargo handback: frame 73 draws the weapon (renderers=4,
model=True) while the Carry layer still poses the arms (state=-947199821, owner=Weapon)` for 8
consecutive frames, `rifle host cargo: the rifle comes back no earlier than the Carry layer
releases the arms`, `rifle host gesture Cargo: Radio is refused while the hands are owned by Cargo`
(and the same for `Releasing`, `Traversal` and `Incapacitated`), and `rifle host gesture: a
suppressed Signal fires on frame N when the hands come back` for 38 frames.

Boundaries: the same `-executeMethod` boundaries as the sections above, plus two of its own. Both
release clocks are stepped by hand because `Time.time` does not advance, so the durations asserted
here are the authored animator ones (`Animator.Update` does advance) rather than wall-clock ones.
And the hosted model is a primitive under the production `BlacksiteSoldierWeaponVisual`, seated at
the weapon root rather than on a solved palm, so the un-board seating assertion only proves the
model is no further from the palm than it is in the steady state; it becomes a real seating check
once S3.2's dominant seating lands. `artifacts/s33-evidence/render-poses.ps1` renders front, side
and rear orthographic stick figures with the weapon frame and palm points from any S3.1-format
`poses.json` for the human visual gate; it is inspection tooling, not a check.

## Rifle support-hand pose probe and grip contract (#874 S3.1, S3.2)

`RiflePoseProbeChecks.cs` runs after the lifecycle checks. It began as a measurement probe (S3.1)
and still logs every number it measures; S3.2 turned those measurements into assertions. It builds
the actual `BlacksiteSoldierVanilla` actor on host and client authority (Harmony prefix on
`IsServerAuthority`, as the lifecycle fixture does) plus a baton actor, binds the authored rig, and
seats the real MX16A4 world model from the explicit `-f2WeaponBundlePath` under
`BlacksiteWeaponRoot`. `Motion` and `All` now forward that path (#1788). A missing argument,
missing or unloadable file, or bundle without a usable GameObject (a renderer and no missing
scripts) fails with `#874 S3.2:` plus the path and reason; there is no stand-in model.
`[PROBE][RiflePose] MODEL` logs the path, chosen asset and whether the bundle was loaded here or
reused by case-insensitive filename identity. Only a bundle loaded by the probe is unloaded.
Each frame runs the production path only,
`UpdateEquipmentPresentation` -> `DriveAimPose` -> `Animator.Update` -> `EvaluatePose`, so
`SetCarrying`, the release predicate and hand ownership are production's; `BlacksiteRiflePose.Apply`
is never called directly. Every pose is captured twice, raw after `Animator.Update` and solved after
`EvaluatePose`, over `StandingPatrol` aimed and not, `StandingAimed` level and at 25 up and 20 down,
crouch, `CrouchFire`, `Signal`, walk/run aimed and not, `WalkingFire`, `RunningFire`, reload, cargo
carry and its release window, climbing, hit, death, boarded and a 60-frame drift test. Per capture
it logs one `[PROBE][RiflePose] CAP` line (state, clips, layer weights and states, hand owner,
support weight, `SupportError`, `DominantError`, `FireReadiness`) followed by `WRIST`, `PALM`,
`FINGER` and `WEAPON` lines, and it dumps every full Humanoid pose to
`artifacts/s32-evidence/poses.json`. Wrist angles are flexion/deviation/twist against axes derived
from this rig's own bind pose (documented in the file header); finger curls cover all 30 mapped
finger bones.

The S3.2 contract it asserts, once per peer at its worst state so one failure names the state that
shows it worst: the `Carry` layer weight is 0 and the support weight 1 in every settled
Weapon-owned state; the raw left wrist carries the clip's own articulation instead of sitting on
the avatar default; the solved support palm normal is within 20 degrees of a grip frame the fixture
recomputes each run from the weapon mesh's own handguard section (and `BlacksiteRiflePose`'s baked
constants must match that frame within 2 degrees); `SupportError` stays under 0.01 m and the
dominant seating under 0.001 m; the solved support wrist stays inside 70/30/25 degrees of
flexion/deviation/twist from bind, measured against the same bind reference the solver reads from
the skinned mesh's bindposes; the dominant elbow bend plane stays within 45 degrees of the raw clip
at 25 up and 20 down; one full cargo cycle leaves the raw dominant wrist and hand within 1 degree
and 0.01 m of where the same `Animator.Play` left them before it; no ownership transition moves the
rendered support hand more than 0.30 m further than the clip's own hand in one frame; no
Weapon-owned state renders an open support hand (index/middle proximal curl under 20 degrees); and
the baton loadout builds no rifle solver and holds no carry weight. Failures are collected and
logged as `[PROBE][RiflePose] FAIL` lines and then thrown together, so one run reports all of them.
Fewer than eight readable vertices in the handguard slab is a recorded failure, not a
renderer-bounds substitute for the grip frame (#1788). On the All path `NativeChecks` prefetches the model and a
copy of its mesh vertices before the first awaited frame, because Unity refuses non-readable mesh data once a
frame has played; `Motion` runs the probe before its first await.
Its PASS line starts `PASS rifle pose probe:` and reports the state, capture and peer counts
followed by the contract. Boundaries: `-batchmode -nographics`, so nothing is rendered and no view is inspected; the
`-executeMethod` run elapses no frames, so every frame is stepped by hand and `Time.time` never
advances, which is why the carry-release window is moved by writing `_carryReleaseUntil` and mission
cargo carriage is flipped with a Harmony prefix on `HasOccupiedCargoHands`; the bundled controller
carries no editor-side layer list, so state names are recovered by probing `HasState` with clip-name
and curated hashes; and one clearly labelled fixture-side experiment drops the `Carry` layer weight
to zero for two states, which is how S3.1 identified the layer that owned the hand and which now
only reproduces what production already does. Nothing here is a rendered judgement: how the grip
reads at gameplay distance from the front, side and rear is a live check. Findings live in
`artifacts/s31-evidence/FINDINGS.md` and `artifacts/s32-evidence/` (local-only).

#1271 S6 (a) adds two rows per rifle peer, run after every other sweep so row (b)'s two captures keep
their Aim-layer idle phases (`Animator.Play` on layer 0 never resets that loop). A1 (`RunRestHold`): in
`RifleIdle`, `RestWalkForward` and `RestRunForward`, not aiming, the solved rifle's grip axis
(`DominantPalm` to `SupportPalm`) lies within 5 degrees of the line between the two palms the solver
starts from, read by a Harmony prefix on `BlacksiteRiflePose.Apply`; the clip-held rifle's angle is
printed beside it, and it is what a rotation solved only when aiming leaves at rest. A2
(`RunCrossingGrip`): a 0.4 s interior jump as production publishes it (`_jumpingPose`, kind `Jump`,
a rate `ShowsJumpClip` refuses, and on the host the leg on the navigator) keeps the owner that held
the hands: a rifleman stays `Weapon` with the rifle drawn, support weight 1 and `SupportError` under
0.05 m on every frame, and a carrier stays `Cargo` with the carry clip held. On the host the navigator
takes both hands for a 0.8 s jump and not for the 0.4 s hop. A `Disabled` weapon in `Weapon`-owned
hands keeps the support weight at 1. The host pass also renders `rest-walk-rifle` when
`-RenderDirectory` is given.

#1283 S3b: `RunRestHold` ends with `#1283 S3b: the controller carries no LowReady layer`, which
requires `GetLayerIndex("LowReady") == -1` on the bound rifle controller. Two stance-return
sweeps follow `RunCrossingGrip`, each captured at normalized marks 0, .25, .5, .75 and .95 with
CAP/WRIST lines logged at every mark. `Transition AimToRest` (settled in `StandingAimed`, then
`Aiming` false and the state played by name) feeds both its WRIST readings and its
`maxSolverStep` into the per-peer grip contract above. `Transition SlungToRest`
(`HandsUnavailable` true through `RestToSlung`, then false and the state played by name) feeds
only its `maxSolverStep`, over the whole draw. The runtime pins the support hand (owner `Weapon`,
weight 1) for the whole draw, so mid-draw wrists are not a grip state. A replay,
`Transition SlungToRest settled`, feeds the grip contract from its .95 capture alone. Like every
grip sweep, its carry and support-settle minima also read frames 8 and later of that replay.
`RunStroll`'s `#1283 S3b A1` row sweeps the production `StrollBlend` over MoveX -1..1 at MoveZ
.3-.55, not aiming. It requires MoveX written 0, the rest children (`RifleIdle`,
`RestWalkForward`, `RestRunForward`, `RestWalkBackward`) at >= .95 combined weight, and each aimed
clip at <= .05. `StrollBlend` keeps no per-soldier side, so the diagonal-tree Motion and
misplaced-diagonal rows went with the `ForwardDiagonals` stroll profile.
`RunRestSource` runs last on each rifle peer, after the grip assertions. Each bundled
`RestWalkForward`, `RestRunForward` and `RestWalkBackward` clip is played alone on the soldier's
Animator (a `PlayableGraph`, foot IK off, the controller detached, then restored and rebound) at
phases k/8 of one cycle. It logs `[PROBE][RiflePose] RESTSOURCE peer= clip= k= lH= rH= span= ref=(..)`
and requires `#1283 S3b A1: the bundled <clip> on the soldier reproduces its source FBX within 0.05`.
Every lNormHH, rNormHH (hand height below the head over the hips-to-head distance, root-local)
and spanNormArm (hand span over the left arm chain) must sit within 0.05 of the source FBX's own
per-phase value, copied from the S3b E2 probe's SOURCE rows. The Rifle Idle 2 avatar import
misses by 1.45-1.74, so the row fails on contracts bundle 625ca139.

## Baton victim flash shell and surface contact (#1271 S6, A5)

`HitContractChecks.RunFlashCapture` (focused `Hit` group, graphics device) plays the production
flash on a Flowerman-sized trigger capsule (0.6 x 2.6 x 0.6 m) and a Hoarder-Bug-sized trigger box
(0.8 x 0.7 x 0.8 m), each found through `ResolveBody` from a plain `EnemyAI` root. Per victim it
prints `A5 shell <victim>: body= shell= offset= width= surfaceError=` and requires the strands to
cover at least 75 % of every axis of the body's bounds, centred on it (within 15 % of the axis plus
`ShellLift`), to stay within the bounds plus `ShellLift` + 5 cm, every point `ShellLift` +/- 2 cm
outside the collider, and every world width at most 0.03 m. `A5 contact` rows run production
`BatonContactPoint` on a non-convex capsule `MeshCollider` and a `CharacterController` with a
segment through the body and one grazing the bounds' corner: the contact is within 2 cm of the
surface and its normal points out. Restoring the fixed-size burst (or a partial wrap such as the
first 1.9 rad cut) fails the shell rows; restoring `bounds.ClosestPoint` fails the contact rows;
ray-testing the `CharacterController` fails its contact rows (the ray misses it here); restoring
the zero-only normal fallback fails the through-body normal rows. With `-RenderDirectory` each
victim also gets a render-only grey primitive of its collider's shape and the check writes
`spark-flowerman.png` and `spark-hoarderbug.png` at the flash peak (built-in preview, not HDRP).

## Melee connect envelope and the swept baton (#874 S2.1b, S2.1r)

`MeleeReachChecks.cs` runs between cadence and connect in the focused `Hit` group, on the same two
bundles. It builds one production actor with the real baton sockets, model and skeleton, parks a
player-sized contact capsule and drives the production `TickBatonSweep` over each authored hit
window, sampling the attack clips on production's own 60 Hz frame grid so the swept capsule
endpoints are the ones a running server builds.

The weapon geometry, measured first (`S21B_BATONMESH`): every vertex of every mesh under the
bundled baton model, expressed in the model's own local frame - the frame the production sweep
builds its points in - runs from y = -0.105 to y = 0.617 m with a maximum radial extent of 0.027 m.
Above `HeadOffset - HeadRadius` = 0.39 m the mesh reaches only 0.106 m from the head point, well
inside the unchanged 0.18 m head radius, so the head is not inflated. Below it the measured
half-thickness is 0.0240 m, which is where `BlacksiteBatonPolicy.ShaftRadius` = 0.03 m comes from -
the measurement rounded up to the centimetre - and the fixture re-measures the mesh and asserts the
authored value against it rather than taking it on trust.
Editor `MeshUtility.AcquireReadOnlyMeshData` reads those vertices even when the shipped mesh is not
CPU-readable; the check does not alter its import settings or substitute bounds for mesh geometry.
The grip limit uses the clipped world-space grip-to-head length, not the unscaled local offset,
plus the same head-radius and 0.05 m contact allowance; an authored low strike adds its floor drop.

The envelope measurement, not an assertion about constants: the contact is swept from 0.60 to
2.80 m in 0.05 m steps, at bearings 0, +-15, +-25 and +-35 degrees and at floor steps of 0, +0.3 and
-0.3 m, for each of the three swings - 63 columns - and both walls of the straight-ahead,
level-ground column are then refined to 0.01 m. Straight ahead the three swings connect over
0.98-2.35, 0.73-2.35 and 0.73-2.27 m, so the envelope all three share is 0.98-2.27 m, 1.29 m wide.
A crouched 1.5 m capsule centred 0.7 up is scanned the same way and reported.

Those inner walls are what S2.1r changed. While the sweep tested the weapon head alone the same
measurement read 1.47-2.63, 1.52-2.77 and 1.13-2.27 m, a shared envelope of 1.52-2.27 m: the head
is the far end of the weapon and passes over anything closer than its own arc. Sweeping the shaft
too moves the inner wall in to 0.98 m, inside the 0.95 m lane clearance plus the margin, so nothing
the close-in can physically be standing beside is under the arc. The shared outer wall remains
2.27 m; #1219's confirmed-hit root guard clips the first two previous outer walls, 2.63/2.77 m,
to 2.35 m without changing that shared band.

Derivation, asserted against that measurement: the minimum attack range and the attack gate must
each sit 0.10 m inside a measured wall, and the settle band `[stand-off, stand-off + stop + slack]`
must sit 0.10 m inside both of those. The chain needs only 1.08 m and 2.17 m; the shipped values are
1.27 / 1.72 / 2.07 / 2.17 m after #1019 lowered the old 1.62 m minimum. The shaft's additional
0.54 m of shared envelope is all at the inner end,
where what sets the minimum range is no longer the geometry but body separation and the fact that a
swing begun from inside two body radii lands with the hand already through the target. The stop
stays 0.15 m - the floor `BlacksiteApproachProfile` clamps to - because the stop is spent against
the outer wall and that wall did not move.

Assertions: the shaft radius is the measured mesh half-thickness rounded up to the centimetre and
the head offset and radius are unchanged; the envelope of each swing is one contiguous band, not a
set of slivers; it reaches in to within the margin of the lane clearance; a contact parked at the
stand-off and at the worst settle is struck by all three swings on level ground and on a 0.3 m step
either way - the assertion S2.1 lacked; off the nose, where the arcs are one-sided, swing 0 covers
the whole settle band at every admitted bearing and floor step and at least two of the three swings
always do, with no more than the ten measured lateral columns empty; crouched, every swing's band
straight ahead is contiguous, a swing that reaches a crouched contact straight ahead at all reaches
it across the whole settle band, one that does not clears it by a positive measured height, and
every bearing in the cone is covered by at least one swing at both ends of the settle band; a wall
in front of the raider blocks all three swings against a contact at 2.20 m, placed from the
measurement so that it really is beyond the furthest the hand ever reaches inside a window; and no
swing strikes a contact standing beside the actor half a metre behind the weapon's own rearmost
plane.

The S2.1 pair is still refused, and the fixture now says so for the reason that is true. The
head-only sweep passed over 1.15 m with two swings of three, and that miss was the evidence; the
shaft sweep reaches there - `S21B_OVERTURNED` is 18 hits of 18 where it was 8 - so what refuses
S2.1's [1.15, 1.60] m band is the policy's minimum attack range sitting above the whole of it.

Fixture boundaries, all deliberate. The animator is sampled by hand because the headless run is one
synchronous frame, but every sample lands on the 60 Hz grid production would call the sweep on. The
contact is a `CapsuleCollider` carrying the player controller's own dimensions rather than a
`CharacterController`: measured here, a `CharacterController` added in a batch-mode editor session
is returned by neither `Physics.OverlapCapsule` nor `Physics.OverlapSphere`, so a controller contact
would have measured a silently empty envelope. A floor offset is a vertical displacement of the
contact capsule, not a second baked floor. Network dispatch, player damage application and combat
eligibility are boundaries; the sweep, its occlusion casts, the contact geometry and line of sight
are production and run against real colliders.

What the shaft sweep fixed, and what it measured as unfixable by any sweep. Fixed: the radial dead
zone. The shared envelope's inner wall moved from 1.52 m to 0.98 m, so a contact anywhere the
close-in can stand is inside the arc; a crouched contact straight ahead is now reached from 0.75 m
by the swing that reaches it, where the head alone did not begin until 1.75 m - three centimetres
outside the stand-off; and 1.15 m, which two swings of three passed over, is now struck by all three
at every floor step.

Not fixed, and measured rather than asserted. Swing 1 still never connects at +35 degrees and swing
2 still never connects anywhere on the left half of the cone, so the same 10 of 63 columns are
empty: those bearings are where the weapon never travels, and a sweep can only test where the
weapon is. Straight ahead a crouched contact is still struck by swing 1 alone; `S21B_SHAFT` reports
why, from the whole shaft rather than the head - swing 0 holds its grip at or above y = 1.55 m
through its window and clears the 1.45 m crouched capsule by 0.172 m, swing 2 clears it by 0.155 m.
Closing either would take a re-authored clip or an inflated radius, and both are out of scope.
`S21B_CROUCHSETTLE` also records the guarantee that does hold crouched: every bearing in the cone is
covered by at least one swing across the whole settle band.

A third stance since #1010: a 0.30 m body on the floor, the grounded snare flea the 2026-09-12 run
swung at for 23 s and passed clean over, because every capsule laid along the weapon sweeps between
waist and shoulder height. `S21B_LOW` and `S21B_LOWSETTLE` measure what reaches it - the two low
capsules the strike frames add, a drop from the weapon head to the member's own floor plane and the
weapon's own shadow lying on that plane from the grip's projection to the head's. Only a contact
whose whole collider is below `BatonLowContactHeight` (0.7 m) is eligible for either, so the
standing envelope above is untouched. The assertion is the crouched one's shape - at least one swing
across the whole settle band straight ahead - and with the shadow capsule that is swings 0 and 1,
whose grounded bands run [1.15, 2.35] and [1.00, 2.35] m against a [1.72, 2.07] m band.
`S21B_LOWGRIP` measures the part of this that is a judgement rather than a fix: the shadow capsule's
near end lays a 0.18 m ground disc around the point under the member's own hand, so a grounded body
beside or slightly behind that hand is now struck - on all three swings, at 1.13 to 1.32 m on
bearings -39, -8 and +31 degrees - where only the head's arc could reach it before. That is a
widening of where a grounded contact may be hit from, retained by #1219's accepted bounded
low-strike allowance rather than a new radius increase.

One measured fixture boundary of its own: the occlusion cases the shaft alone could carry cannot be
interposed. `S21B_OCCLUSION` scans every distance of both stances for a strike the head cannot make
where a plate could be placed on the production cast's own line - hand to accepted contact point -
and finds none, because on these clips the shaft crosses a contact only once the hand is already
touching it. The shaft capsules pass through the identical `BatonContactClear` gate with their own
endpoints, and what proves the gate still holds with them live is the wall case: a wall at 1.66 m
blocks all three swings against a contact at 2.20 m.

PASS line: `PASS measured the melee connect envelope of the whole swept baton on the actual
equipment bundle and derived the close-in from it: the bundled baton mesh runs from 0.024 m
half-thickness below the 0.57 m head to 0.106 m around the head point, so production sweeps the head
at its unchanged 0.18 m and the shaft at 0.03 m along the whole grip-to-head segment; ... the three
authored swings connect straight ahead over [0.98,2.35], [0.73,2.35] and [0.73,2.27] m once both
walls are refined to 0.01 m, so their shared envelope is 0.98 to 2.27 m - reaching in past the
0.95 m lane clearance where the head alone stopped at 1.52 - ...; the unchanged 1.27 m minimum range
and 2.17 m gate still clear that envelope by 0.10 m and the 1.72 m stand-off through the 2.07 m
worst settle clears those by 0.10 m again ...; a wall in front of the raider still blocks all three
swings and nothing is struck behind the hand; off the nose the arcs stay one-sided, which is where
the weapon travels and not what it is swept as ... 10 of 63 scanned columns never connecting ...;
and a crouched contact is now struck across 0.60 to 2.35 m, by at least one swing across the whole
settle band at every admitted bearing and by swing 1 contiguously from 0.75 m straight ahead, while
swings 0 and 2 clear a crouched contact straight ahead by 0.172 and 0.155 m of measured height that
no sweep radius may close.`

Gameplay acceptance: on Vow or March with host and one client, walk straight into a baton raider
until you are touching it. It must step back out to about 1.7 m and then swing, never swing from
contact range, and its `[UAT][Melee]` line must read `inside minimum reach: range=...` while it is
backing out. Then stand still at about two metres and take the hits. Then crouch, still straight in
front of it, and expect roughly one swing in three to land - not none. The two that pass over you
are swings 0 and 2, whose whole weapon stays 0.17 and 0.16 m above a crouched capsule; step to your
right, into the raider's own left, and the count should rise. Watch also that a raider on the far
side of a railing or a doorway frame still cannot reach you, and that walking in to touching range
is not itself a way to be hit: the raider should back out and strike, not swing from your face.

Hover and sloping-ground deployment (#873): the shared search completes its ground candidates
before considering the cable fallback. Ground support permits an eight-degree fitted bank and
catwalk overhangs; all four feet and hull clearance remain mandatory. `RappelChecks.cs` keeps the
cargo cable ownership rows (`CargoUsesCable`).

All five optional moon fixtures now run the complete post-arrival pass. Their corridor walker
executes authored world ladders.
The fixtures do not certify host/client player controls, final cable appearance or whole-raid
combat interruption; replay those in game. Pass `-UnityEditor` explicitly when several Unity
patch versions are installed to select the intended version.

## Two silent v14 regressions and the mission cover ring (#874 S11 U2)

`RunNative.ps1` includes `SquadRegressionChecks.cs`, which runs from `HandoffChecks.cs` after
`CombatVetoChecks.cs` and prints `PASS squad regressions W1 W3 I6 I8 (#874 S11 U2)`. It records
its failures through `BlacksiteCombatVetoChecks.Record`, so one run reports every case rather than
aborting on the first, and the aggregate is thrown by `MeleeApproachChecks` at the end of the run.

W1, the target commitment. The compiled `BlacksiteCombatController.SelectTarget` is driven directly
on a real member with two ordinary player contacts. `Time.time` cannot advance in a headless run, so
an elapsed commitment is written the way the runtime stores it, by putting the deadline three
seconds in the past. The fixture asserts that re-selecting the SAME contact on the next think does
not re-arm it and that the ordinary candidate the +80 margin was refusing is then taken on that very
think; that a LIVE commitment still refuses one and still yields to a 500-scoring drive carrier; and
that S10.1's swing lock, which is gated on `BatonSwingInFlight` and never on this clock, still holds
its contact through an arc with the commitment expired and still logs `target locked through swing`.
On the unchanged tree the first two report `deadline=3.00 s from now` and `target=still the held
contact`.

W3, squad self-noise (rewritten for #1233 S8). Two members plus a gunner and a walking player.
`RoundManager.PlayAudibleNoise` is replaced by a forwarder to the listening member, which runs
inside whatever squad-noise marking the production emitter wrapped it in, so the production
`EmitFootstepNoise`, the production fire path at the gunfire origin and the production `DetectNoise`
are all real IL, and `ReactToStimulusServer` is observed. It asserts that an unattributed noise
still stamps the player-hearing clock (the positive control), that a squadmate's footstep at 2 m
and a squadmate's shot at 3 m each reach the vanilla listeners (one audible noise) and are no
stimulus at all - the clock stays open, `ReactToStimulusServer` is never asked, the replicated
`ReactionSequence` does not move, no `[UAT][Reaction]` line prints - that the second stimulus
clock (`_lastSquadNoiseTime`) no longer exists, that the director's relay of a player-shaped
noise still stamps the clock, and that the same member then still hears a player walking 6 m away -
which since #1293 R1 also leaves that player in the squad table as a `Heard` Player row
(`Player/Heard`), so the player search and response see a heard player.
#1283 S7a adds that the same walker, un-configured (stowed) and then carrying the Boarded pose flag,
announces no footstep noise at all.
Acquisition is a fixture boundary here: sight (`EvaluatePlayerSight`, answered "not seen") and
`CanHearPlayer` are supplied, because `ReactiveChecks` and `SightChecks` own those; the hearing
branch under test is the member's own `PerceiveServer`, run once on a fixture-owned table. The 1.5 s
noise reaction debounce is a
different throttle and is cleared between sub-cases rather than waited out. On the S3 tree the
footstep and the shot each ask `ReactToStimulusServer` once and advance the sequence.

I6, the cover ring. A corner - a 2 m slab whose edge sits 0.35 m to one side of a slot's sight line
to the contact - and an open slot on the other side of the same contact, both scored through the
shared `BlacksiteCombatController.PeekCoverScore`. The covered slot scores 6.0 against the open
slot's 3.5. On the unchanged tree, where the scorer is not shared yet, the fixture reproduces the
ring's own single linecast instead and the covered slot scores -12 against 0, which is the defect.

I8 is not here: `RegroupOutnumbered` and the tally that feeds it are Unity-free, and both are pinned
in `tests/BlacksiteBehaviourRegression`.

What the fixture does not cover: the live acquisition scan that produces the same-target
re-selection W1 is about; whether a rotated lane is walkable in a real facility; directional or
occluded hearing, which is untouched; and how the new ring ranking reads against real level
geometry. Those are live gameplay.


## The Giant Sapsucker releases a dead soldier (#947 S12 U1)

`RunNative.ps1` includes `KiwiThreatChecks.cs`, which runs last from `HandoffChecks.cs`, after
`SquadRegressionChecks.cs`, and prints `PASS kiwi dead-threat release (#947 S12 U1)`. It installs the
production `BlacksiteKiwiThreatPatches` prefixes on the shipped `GiantKiwiAI` bodies with its own
Harmony instance and unpatches them in its own `finally`, so it drives real
`CheckLOSForCreatures`, `DoAIInterval` and `HitEnemy` IL against the built Release assembly. It
records every failure and throws one aggregate, so a run reports all four cases rather than the
first. **The fixture assumes no other mod patches `GiantKiwiAI`**: it is written against shipped
vanilla IL only, so ScandalsTweaks, Buttery Fixes, LethalElements, ReXuvination and Spawn Cycle
Fixes are all assumed absent. All five are present on the Cuckoo profile, where only live play
decides.

B1, the release. The bird holds soldier A in `watchingThreat` and `attackingThreat` and carries A's
transform on `seenThreatsHoldingEgg`. A dies the way the runtime kills him - `isEnemyDead`, then
`HandleDeadState`, which disables every collider so the 40 m overlap can never re-scan the body. The
fixture asserts that the corpse reports threat level zero while a living soldier does not, that the
direct release clears both fields outside the attack state and prunes the corpse's egg-thief mark,
that the same happens through `BlacksiteMonsterCombatAdapterRegistry.NotifySoldierUnavailable` (the
entry `BlacksiteSoldierAI.KillEnemy` already calls, whose ledger release used to be a no-op), and that
`PruneLiveSoldier` - the entry S12 U3's hostile latch calls when it cools - clears a LIVING soldier's
mark, which vanilla never does for a non-player threat.

B2, re-adoption, through the real vanilla AI interval. State 2, the corpse in both fields, one nest
egg and a living soldier eight metres out on a layer-19 root collider. After one interval both fields
must be the living soldier. It also asserts that a state-2 release never leaves `attackingThreat`
null, because `GiantKiwiAI.cs:1903` dereferences it before its own null check, and repeats the
adoption through the scan shape states 0 and 1 use. On the unchanged tree the `:621` stickiness test
keeps the corpse, which is the run-2 defect.

B3, the give-up. With nothing living to adopt, `timeSinceSeeingThreat` must pass the shipped four
seconds and the bird must leave state 2, and the interval must not throw. This case passes on the
unchanged tree by design: it is the regression that fails the moment `attackingThreat` is nulled
inside state 2.

B4, the hit reaction. `HitEnemy` with a null `playerWhoHit` - exactly what a soldier rifle passes -
takes the nearest layer-19 collider within six metres of the eye and indexes `tempColliderResults[-1]`
when that overlap is empty, after the damage has landed. The fixture fires one hit with nothing in
range and asserts the damage still lands and nothing throws.

Boundaries, all of them network delivery or path validation and none of them a threat decision:
`EnemyAI.Awake/Start/Update/DoAIInterval`, `GiantKiwiAI.Start`, `BreakIntoShip` (it needs a ship
door), `SwitchToBehaviourState(OnLocalClient)`, `ChangeOwnershipOfEnemy`, `SetDestinationToPosition`,
`PathIsIntersectedByLineOfSight`, `SyncWatchingThreatServerRpc` and the `NetworkObjectReference` its
argument is built from, which refuses an unspawned fixture object. The `:621` adoption test, the
`:1943` reassignment, the `:1970` give-up clock, the egg-thief list and the `:3342` hit reaction all
execute unchanged. The fixture puts the candidate collider on the soldier ROOT because vanilla
resolves `IVisibleThreat` on the collider's own transform; which authored capsule the shipped prefab
presents to that overlap is a live question, and run 2 proves at least one of them resolves.

`VanillaRosterChecks.cs` gains a Giant Kiwi row (no new PASS line): the matrix carries a row naming
`GiantKiwiAI` with a support level that is not `Unsupported`, and a `FixtureKiwi` roster actor builds
through the same helper as every other entry with that shipped type as its base. The support LEVEL is
deliberately not pinned, because S12 U3 rewrites this row to `AvoidUnlessHostile` while the hostile
latch is cold. `MonsterReciprocityChecks.cs` gains the kiwi collision path (no new PASS line):
`GiantKiwiAI.OnCollideWithEnemy` deals the native `HitEnemy(4)` to a non-Tiny soldier once, is
suppressed by the shipped 0.15 s enemy-hit window, and does nothing when the bird is not attacking,
is off the ground, or the soldier is already a corpse.

Gameplay acceptance: on a sapsucker moon, after the bird kills a soldier it must turn on the nearest
living one within two seconds or leave the corpse within four, and one
`[UAT][KiwiThreat] … release … reason=dead` line must appear per death. Whether the release survives
the five other mods that patch `GiantKiwiAI` on the Cuckoo profile can only be answered live.
`RunNative.ps1` includes `KiwiSightChecks.cs`, which runs from `HandoffChecks.cs` after
`SquadRegressionChecks` and emits
`PASS kiwi aim and sight agreement (#947 S12 U2)`. It is the #947 S12 U2 reproduction: the
2026-09-10 Deluge run fired 120 rifle bursts at a Giant Sapsucker and produced exactly one
`[UAT][Shot]` (log line 34879) and zero `cancelled` lines, because `GetCurrentAimPoint` aimed at the
bird's `eye` about five metres up while `HasCombatLineOfSight` discarded that point and tested
`transform.position + up * 1.1`. The fixture builds a real `FixtureKiwi : GiantKiwiAI` actor 9.30 m
from a real soldier, its `eye` 3.60 m above its root, a body collider on layer 19 (outside
`collidersAndRoomMaskAndDefault`, so the sight linecast passes through it exactly as it does in the
game while the shot trace still hits it) and a rock on layer 11 across the bird's head only.

- C1, `KIWI_AIM_SIGHT_AGREE`: the built `HasCombatLineOfSight` and the built
  `ResolveAuthoritativeShot` must give the same answer about that bird - either both refuse, or the
  round resolves `Enemy` - and the agreed answer here is a hit, because the torso is in the open.
  The aim point must sit no more than 2.00 m above the root, and the sample that cleared must BE
  the aim point. A full-height rock is the negative control: all three body samples blind and the
  round refused. On the unchanged tree this reads
  `visible=True, aimPoint=(700.00, 3.60, 709.30), impact=World`.
- C2, `KIWI_BAND_DISTANCE`: the distance the rifle band is decided on equals the root distance of
  the bird's row written by `PerceiveServer` with the member's sight bit set (#1293 R1), and equals
  the number `[UAT][Sighting]` prints when that line is captured. On
  the unchanged tree the band reads 9.97 m against the sighting's 9.30 m.
- C3, `KIWI_NO_EFFECT_MOVES`: `BlacksiteCombatPolicy.RepositionReason` returns `NoEffect` at a full
  magazine of rounds without an enemy impact and `None` one round short of it; the controller's
  counter advances on a round that resolved `World` and clears on one that reached the bird; and
  `UpdateTacticalMovement` names `NoEffect` as its movement reason. The runtime half runs against a
  rock at shin height, which is the residual case this unit does NOT close - the low body sample
  clears, the round aimed at the torso still hits rock - and is exactly what the magazine rule is
  for. On the unchanged tree the policy answers `None`.
- C4, `KIWI_MISS_DOES_NOT_RENEW`: a round that resolved `World` issues no `ForceAggro`, and a round
  that reached the bird issues exactly one. This is a contract LOCK, not a reproduction: it already
  holds at `main` 148f252. `BlacksiteMonsterTargeting.SignalSoldierThreat` is patched off for it,
  because the gunfire NOISE path forces aggro for every listener inside 24 or 32 m whether the round
  hit or not, and that path is deliberately unchanged by this unit.

The fixture also pins the three appended `[UAT][CombatDecision]` keys (`aimPoint=`, `sightPoint=`,
`impact=`, all after `moveGoal=`), `ThreatRadius` 12,
`MaximumShotRange` 16, the 3.5 to 14 m band and the S10.2 `VisionRange` 15.

Mods assumed absent: five mods patch `GiantKiwiAI` on the Cuckoo profile (ScandalsTweaks, Buttery
Fixes, LethalElements, ReXuvination, Spawn Cycle Fixes) and this fixture loads none of them. It
asserts vanilla geometry only - an `eye` transform above the root and a body collider the shot trace
can hit. ReXuvination logs `GiantKiwi's colliders have been optimised!` and can strip that collider,
which would turn C1's `Enemy` impact into `World` live; the fixture cannot see that.

Fixture boundaries: server identity, diagnostics gating, aim alignment, the fire animation, the
agent hold, the networked shot presentation, the squad gunfire report and the gunfire-noise signal.
Nothing about the sight test, the aim point, the shot trace, the impact classification or the
reposition decision is replaced.

What the fixture does not cover: whether a real sapsucker's body collider actually occupies the
clamped centre-of-mass point on a real moon; whether a contact seen only by the shin sample is
common enough for the magazine rule to be the dominant remedy; and whether `forced acquire` stops
repeating live, since the gunfire-noise path that also emits it is out of scope here. Those are
live gameplay.
## The melee lane approach and the interior summary (#874 S12 U4)

Two fixtures in two files carry this unit, and they run at different points of the native list, so
they share one reproduction ledger (`BlacksiteCombatRecoveryChecks.Note/Clean/Aggregate`, the S10.1
pattern): each records its cases instead of throwing where it stands, each prints its own PASS line
only when its own cases are clean, and the last of them to run fails the run with every case in the
ledger. One baseline run therefore records all of them.

`MeleeCadenceChecks.cs` gains Part G. Six peer soldiers claim every lane on the contact's stand-off
circle through the real static claim table, so the production `IsBatonLaneTaken` refuses the whole
ring exactly as run 2's `blocked=lane N held by a squadmate` did. At 10.66 m the member must report
`Repositioning` with a goal on the lane's bearing 3.44 m from the contact, and must claim that point
(`claims=7`); at 3.00 m, inside the derived hold range, the `HoldingLane` stance is unchanged. The
commit is then measured over two scripted encounters: a contact charging at 4.6 m/s from 12 m is
never committed to at a range outside the connect band (before the fix the commit lands at 6.204 m
with a predicted 2.064 m, which is run 2's eight aborted swings), and a contact that closes at
1.5 m/s and stops at 1.9 m is still committed to at 1.900 m exactly as before, so the S10.1
predictive commit is proven intact rather than merely claimed.

`CombatRecoveryChecks.cs` carries the interior summary and prints
`PASS interior reachability summary (#874 S12 U4)`. It runs against the production manifest on a
real mission controller with the Y4NGZCore tally supplied and
the floor list stubbed (a `NetworkList` cannot be enumerated natively, the `DutyChecks` boundary):
64/17 logs `[UAT][Interior] tiles=64, reachable=17, excluded=47, floors=..., folded=0` once, a
repeat tick with the same verdict logs nothing, and 64/60 logs nothing at all. The duty board's
reading of the scan before it plans against it is asserted on the IL.

What only live gameplay can decide: score A2's worst run on Deluge; whether a baton member reaches
2 m of a stationary contact within six seconds of contact; and whether preferring the reachable
floor is enough on a facility like run 1's HangarFlow.

## Kiwi avoidance and egg footprints (#948 S12 U3)

`RunNative.ps1` includes `KiwiAvoidanceChecks.cs`, which runs from `HandoffChecks.cs` after
`SquadRegressionChecks` and emits `PASS kiwi avoidance and egg footprints (#948 S12 U3)`. It builds
a real `GiantKiwiAI` (the `FixtureKiwi` actor pair) and a real `KiwiBabyItem` (`FixtureEgg`) on a
baked navmesh strip with a real `NavMeshAgent` soldier, and drives the production predicates
directly. Everything the change adds is resolved by reflection with a fallback, so the same file
runs against the unchanged tree and fails there as a wrong answer rather than a missing symbol.

Mods assumed absent. Five mods on the Cuckoo profile patch `GiantKiwiAI` (run 2 lines 393-1004 and
23635): ScandalsTweaks, Buttery Fixes, LethalElements, ReXuvination and Spawn Cycle Fixes. None is
installed here, so `protectNestRadius` is the authored 7 m, the bird keeps its authored colliders
(ReXuvination strips them), and nothing but vanilla and this mod writes `watchingThreat`,
`attackingThreat` or `seenThreatsHoldingEgg`. The same statement is in the check's PASS line.

A1, a cold bird. `WeaponsExcludedFor` is true, the member's own `CanConsiderEnemy` is false,
`BlacksiteHazardAwareness.IsHazard` is true, `GetSupportLevel` is `AvoidUnlessHostile` (5), the
passive-acquire ledger's one table read (`PassiveAcquires`) refuses it, and `BlacksiteVanillaMonsters.SoldierReaction` returns the
bird for the evade branch. On the unchanged tree the first of those is already false, which is the
run-2 defect: the squad opened fire on a bird that was minding its nest.

A2 and A6, the latch. `NotifyAttackedByEnemy(bird)` latches hot with `cause=damaged` for
`HostileLatchSeconds`; a state-2 bird with a member on its egg-thief list latches with
`cause=eggThief`; a member inside `BatonAttackRange` of a state-2 bird latches with
`cause=cornered`; `ForceAggro`, which is what a soldier's own shot does, latches nothing. The latch
is held while the bird is in state 2 and cools when its deadline passes, and on cooling a live
soldier that is no longer standing inside an egg footprint is pruned from `seenThreatsHoldingEgg`
while one that is still on an egg keeps its mark. `Time.time` cannot advance inside one headless
editor call, so the fixture ages the latch deadline and releases the 0.32 s poll cadence by hand,
the way every other Blacksite fixture drives its own clock.

A3, the egg footprint. `BlacksiteHazardAwareness.Nearby` answers about an egg, and still answers
`null` about empty ground. The member's hazard read is the squad pass's read of the bird's Hazard
row (#1293 R1), and since #1305 H the egg is a route constraint: a member 12 m before the egg -
outside the disc, with no path through it - is not answered at all (no request and no
`[UAT][Hazard]` line), and a member inside the disc asks its own motion owner for one way out,
issuer `order:HazardEscape`, to a point beyond the egg disc.

A4, salvage and pickup. A spawned `KiwiBabyItem` with `isInFactory = true` and `scrapValue > 0` is
excluded by `ExcludedSalvageIdentity`, and ordinary scrap in the same place is not. The
scrap-side halves of the salvage filter (`itemProperties.isScrap`, `NetworkObject.IsSpawned`)
cannot be built headlessly - an `Item` ScriptableObject from a plugin assembly has no MonoScript,
and `IsSpawned` needs a NetworkManager - so the check drives the identity half, which is the half
this unit changes.

A5, the landing ring. `NestAvoidMetres` is the nest footprint plus the existing
`BlacksiteDeploymentPolicy.GuardLeash` and nothing else; run 2's own site, 4.3 m from the nest, is
refused with a named reason and a site one metre outside the ring is not; and the reason is
counted and categorised by `BlacksiteLandingSearch`'s own `Reject` bookkeeping.

What the fixture does not cover: that the squad walks around a real nest on a real moon and never
carries an egg; that a real bird ignores them until it is provoked and disengages when it cools;
what the honest `Nearby` answer costs the five manifest node filters on a moon that actually has a
nest; and the hover fallback staying unaffected, which is a call-site fact rather than a predicate.
Those are live gameplay.

## The replica's mesh toggle is gated (#951 S11H U3)

`ReactiveChecks` gains one case at the end of its cargo block, emitting
`PASS replica mesh toggle gated (#951 S11H U3)`. Test 3's March mission called vanilla
`GrabbableObject.EnableItemMeshes` on every Carried and Loaded manifest record on every frame,
outside `LateUpdateReplica`'s `changed` guard: 49,894 `DISABLING/ENABLING SKINNEDMESH: TongueMesh`
lines, 62 per cent of an 80,479-line log, plus eight `GetComponentsInChildren` array allocations per
frame at 91 fps.

The count is taken on the vanilla method itself, with a Harmony prefix that only increments and lets
the real body run, so every `mesh.enabled` assertion earlier in the same fixture still measures the
real toggle. One unchanged Loaded record is held for 120 replica frames and the budget is three
calls, not one: the first frame is a real phase change, and the design allows a one-second reconcile
per record plus one carrier or anchor re-bind. On unchanged code the case reports `calls=120`. The
fixture also asserts that `BlacksiteObjectiveManifestController.MeshToggleCallsForDiagnostics`
exists, so a scored run reports the same number the fixture pins.

What the fixture does not cover: the reconcile itself, because the 120 frames run inside one editor
frame and `Time.time` does not advance, so the case proves the gate and not the sweep; and that the
vanilla `SKINNEDMESH` lines are actually gone from a live log, which is the live gate.

This unit also touches `BlacksiteLandingSearch.Advance`. `Run.ps1` compiles it but does not drive it
unless the extracted moon scenes are present (`-MoonAssetRoot`), so the before/after slice
measurement for #951 was taken by running `BlacksiteVowTouchdownChecks` directly against the cached
`Level3Vow` scene: `maxSliceMs` 9.37 before and 9.20 after, with `candidates`, `approaches`,
`rejected`, `supportRays` and `hullQueries` byte-identical on both sides.

## Commanded speed is achieved, or the reason is logged (#956 S12A U3)

`MotionPacingChecks` emits `PASS commanded speed achieved (#956 S12A U3)`. The 2026-09-10 March
mission achieved 0.14 of its commanded speed (score section 3) with physical vetoes on 9 of 2,190
`[UAT][Motion]` samples, so nothing physical was the throttle. The investigation under
`artifacts/s12a-u3-evidence/investigation.md` measured the agent itself: `agentVelocity` below
0.2 m/s on 74.7 per cent of samples, the agent-believes-it-is-moving case only 11.7 per cent, and a
median goal 2.04 metres away against a 1.10 metre stopping distance, which leaves 0.94 metres of
travel that the agent spends entirely inside its acceleration and braking ramps.

The fixture builds its own 30 by 30 metre floor at (160, 0, 160), binds the real navigator to a real
`NavMeshAgent` on it, and asserts what the production speed application configures: a transit goal
(no reach contract) is commanded the role speed with `agent.autoBraking` false, including at 1.1
metres of remaining distance where the old rule lerped it toward 2.2 m/s; an order carrying a reach
contract is commanded the lerp with `autoBraking` true and its own stop distance; and releasing the
contract restores the transit rule. A changed goal inside the re-issue interval is `Issued` at once
(#874 S4): the interval throttles only a re-issue of the same goal.

What the fixture integrates rather than simulates, and why: a headless batch editor does not tick
Unity's own agent locomotion, so the 8 metre leg is integrated from the values the production code
actually wrote onto the live agent (`agent.speed`, `agent.acceleration`, `agent.autoBraking`,
`agent.stoppingDistance`) under the March re-issue cadence of one issue per 1.4 seconds with 42.9
per cent of it spent rebuilding the path, both measured off the log. The agent, the navigator, the
approach profile and every number fed to the integration are real; only the frame loop is not. On
unchanged code the same integration reports 0.505 and the case fails; after the change it reports
0.920.

What the fixture does not cover: the obstacle-avoidance solver among six real bodies, which is 0.2
per cent of the March samples and needs a live squad; and whether `speedOwner=none` dominates the
far-leg samples of a scored run, which is the live gate. The Unity-free half of the rule
(`CommandedSpeed`, `ClassifySpeedOwner`, the seeded think phase) is pinned by
`tests/BlacksiteMotionStallRegression`.

Assumes no other mod patches `NavMeshAgent` configuration on the soldier actor.

## SquadRouteChecks (#955 S12A U2)

`PASS squad follows the committed route (#955 S12A U2)`

The 2026-09-10 March run gave members 1 to 3 seventy per cent byte-identical destination re-issues
at 36 to 45 a minute, and Lawson's verdict on the video was "a bunch of useless steps every 1-3 s".
This fixture drives the PRODUCTION duty board and the PRODUCTION navigator for six stubbed soldiers
over a five-room synthetic interior on a real baked NavMesh and measures the number that verdict is
about. The interior is four twenty-metre rooms in a line with one side branch off the second, joined
by twelve-metre corridors; the branch is the dead end the squad has to enter, exhaust and leave. The
planner is seeded through `BlacksiteSquadRoutePlanner.FromSynthetic`, so the graph, the route, the
explored set, the dead-end rule, the hop proof against this fixture's own NavMesh and the waypoint
are all the live ones.

Five checks, over 130 simulated seconds. The fixture re-installs each member's path after it warps
the agent forward (#1305 S): a warped agent is pathless, and the planner's travelling test reads the
path state. Before that fix every goal was re-issued 0.25 s later by the navigator's route-end
re-ask, so R1 and R3 failed on every tree.

- R1, over the first minute: each member is issued under twelve destinations, and no member is ever
  issued a point inside `BlacksiteArrivalPolicy.MinDestinationChange` 1.45 m of its previous one
  without a room advance between them. Measured 8 to 9 per member with zero such re-issues; on the
  unchanged tree the same harness reports 80 per member with 57 to 71 of them inside 1.45 m.
- R1b (#1305 S): no follower who is still walking (a path beyond the stopping distance and not
  arrived by the navigator's own `HasArrived` on his issued goal) is issued a new goal behind him,
  that is, with the new heading opposed to the way to his previous goal. Measured 0 on the slice
  against 5 on base 28a8c27d (the dead-end turn at about 20 s, up to 5.1 m short of the old goal).
  The line also prints the old any-body count, the walking re-issues, the behind-after-arrival list,
  and `issues by phase` (before and after the route is exhausted at 54 s).
- R2: every tile the lead enters is the room the committed route named, and the lead leaves the
  dead-end branch within five seconds of the last body reaching it (measured 1.8 s).
- R3: after each step-off the lead is issued at least one `BlacksiteEntranceColumn.HeadwaySeconds`
  0.61 s before every follower, and no deeper place in the column steps off ahead of the one in
  front of it.
- R4 / I1 (#957 S12A U4): over the latest twenty-second window in which the route does not advance,
  each member is issued ZERO destinations. #955 recorded the number and held it under three; #957
  tightened it to zero, which is what "no path re-issue while idle" means.

The same file carries the purposeful idle section, which emits its own line,
`PASS purposeful idle (#957 S12A U4)`. It reads the same twenty-second idle window as facing rather
than as destinations, driving the production `BlacksiteSoldierAI.UpdateFacing` once per tick at the
point the soldier's own Update calls it, and reading `_hasFacingTarget` and `_facingTarget` back
reflectively. `_facingTargetExpiry` joins the clock adapter above, so the per-target hold under test
is the one `FacePoint` wrote.

I2 and I3 are a SECOND twenty-second drive, after every `#955` assertion, and they need to be. The
main run's idle window happens in the entrance room, which publishes one doorway and no corners: the
synthetic tile bounds it shares with `#955`'s checks are centred on the actors, so `bounds.min.y`
sits two metres under the baked floor, which is exactly `BlacksiteSquadRoutePlanner`'s own corner
sample radius, and every corner probe misses. Moving those bounds is the obvious fix and the wrong
one here: it brings `#955`'s guard (d) corner claims to life inside R3's column-ordering check and
breaks it. So the section builds a second synthetic planner over the same graph with floor-aligned
bounds, which is what a real DunGen tile looks like, stands the squad in the three-doorway hallway
(seven targets: three doorways plus four corners) and drives the production idle sweep there,
re-arming it on the board's own four-second cadence.

- I2: every point an idle member looks at is a doorway or corner its own room graph published for
  the room it is standing in; each member visits at least three distinct targets over the window
  (measured four to five of seven); and every hold that both begins and ends inside the window lasts
  between `BlacksiteMotionPolicy.SweepHoldMinSeconds` 3 s and `SweepHoldMaxSeconds` 6 s, plus the
  fixture's own half-second of tick granularity (one quarter-second tick for the write, one for the
  release). Measured 3.50 to 6.25 s.
- I3: the squad stays spread. No target is ever held by four or more of the six members at once, and
  the squad holds at least 3.5 distinct targets on average (measured 4.28 of 7, with three members
  on one target on 20 of 80 ticks and never four). The per-pair coincidence counts and the longest
  stretch any pair spends on one target are printed, and the longest such stretch must stay under
  five seconds of the twenty: six members share one target list, so a pair crossing as their seeded
  holds drift past each other is arithmetic, and what the guard forbids is two members LOCKED
  together, which is what the seeded coprime stride answers. Measured worst 4.50 s.

Fixture boundaries, stated because they matter. A headless batch editor runs one synchronous frame,
so `Time.time` never advances and the Unity agent never simulates locomotion; the fixture owns both
clocks. Its own clock advances in quarter-second steps, and every production deadline (the board's
2 s dwell, its 4 s idle re-arm, the navigator's 0.45 s destination throttle, the search route's 2 s
re-pick and 30 s retention, the support slot's 3 s hold, the 6 s regroup wait, the column beat) is
converted onto that clock the moment production writes it and released at the simulated instant it
would have expired, so the intervals under test are the ones production wrote. Locomotion is one
agent-speed step along the current `NavMesh.CalculatePath` corners, with the production `LateTick`
driven at the fixture's own frame length. The agent's path state is emulated the way Unity's own agent
behaves: the synchronously computed path is installed while the member is travelling and cleared
once it settles inside its stopping distance, which reproduces the March log's `path=none` on 30.9
per cent of samples, the case the old `hasPath`-gated threshold could not see. Issues are counted at
`BlacksiteNavigator.RecordIssuedDestination`, the call every issuing path in the navigator already
makes and the source of the log's own `issued=` record; `NavMeshAgent.SetDestination` is counted
beside it and reads zero, because `EnemyAI.SetDestinationToPosition` writes `EnemyAI.destination`
and leaves the agent write to `EnemyAI.Update`, which a headless fixture never runs.

The same-tick counts in the R3 line are reported, not asserted: a fixture tick is fifteen real
frames and the beats are 0.61 s apart by construction, so no two members can share a frame; the
pairs it reports are adjacent places landing in one tick because 0.61 s is finer than the
navigator's own 0.45 s issue throttle.

What the fixture does not cover: the doorway entrance column and the role-specific corner and
doorway slots, which need a dungeon whose tiles carry doorways and corners the squad actually
crowds; and the live gate, which is score A4 on a March or Vow Shadow Raid.

Assumes no other mod patches `NavMeshAgent` configuration or the duty board on these actors.

## Witness escort traversal and boarding (#965 S14 U3, `WitnessEscortChecks.cs`)

One PASS line covering the three seams an escorted witness has to survive, on a 34 x 12 metre baked
floor with two paired doorways, a 2.5 metre cabin and a ship transform of this fixture's own.

- W1, the paired entrance (#1293 R2). The escort crosses alone through
  `BlacksiteSoldierAI.TransferThroughEntranceServer`; on the witness's own `LateUpdate` (the
  attachment, invoked by hand because this fixture is synchronous) he stands on his seat
  (`CustodySeat` in the escort's yaw, 3 cm) on the far side with the escort's world and an
  `event=world` line. The escort's own exit endpoint moved off the mesh refuses the crossing with both
  bodies where they stood. (Its internal-teleport crossing went with PathfindingLib's internal teleports,
  #1305 G1.)
- W2, the cabin (#1293 R2, R4). `CarryActorWithElevator`, given the car's `Link`, moves the escort by
  the cabin's delta and the attachment brings the witness on his seat by the same delta. Since #1293 R4
  the car carries the squad (#1305 G3): the escort rides on a ride slot of his own, the witness on his seat, and the
  squad trip's occupant count and `ShouldDepart` rendezvous (with its bounded wait) are gone, so W2
  asserts the carry only. The cart's fit gate still has no witness term.
- W3, the ship. A witness standing in the doorway box must block lift-off with no ship-side term
  added. A carried witness outside the facility, standing in the boarding area, must stay `Carried`
  under the record tick: where his body stands loads nothing (#1219 C2). Only his escort's completed
  board crossing (`LoadWitnessRecordServer`) turns the record `Loaded`, writes
  `[UAT][Custody] event=aboard`, ends custody with no break line (#1293 R2: `IsInCustody` false,
  `IsHeldAboard` true) and keeps him a visible passenger. The shared passenger registry assigns a
  reserved seat and carries him with the hull. A record leaving `Loaded` releases that passenger.

Fixture boundaries, all of them setup rather than the behaviour under test: nothing is spawned, so
`NetworkBehaviour.IsServer` is answered true, the replicated escort id is written to its backing
field, the manifest's `NetworkObject` resolution is served from the fixture, and the ship's landed
phase is answered true. W3's seat clears the escort id through the public setter, answered with the
`WitnessCaptureChecks` NGO set from W3 on. The record transition is driven one record at a time,
because a non-empty `NetworkList` cannot be enumerated in this fixture at all. The headless run is
one frame, so the soldier's per-frame witness memo is released and the attachment is run by hand.

What this fixture cannot cover: anything that reaches `MoonEscalationState`, whose
`AsyncInstantiateOperation` field cannot be loaded by a 2022.3.9 editor; since #1293 R4 W2 asserts
the carry only, so nothing it checks needs that type. The doorway queue with a prisoner in it and the look of the visible
passenger ride are live questions.

`WitnessCaptureChecks`' C13 (#874 F11, `-Check Witness`) drives the squad director's real
`UpdatePerceptionServer` every frame before the board pass, as the mission's Update does, with the
C13 mission's `IsInitialized` answered and its `IsServer` written through the shipped setter only
during that call (#1293 R1; the fixture-wide `IsServer` getter prefix cannot reach the pass once
`RifleTargetChecks` has compiled it with the getter inlined, as it has on the All path): the pass
publishes the witness's `Live` row, and without it there is no stand to resolve and the planner
sends the operator to his own feet. `PatrolChecks` (`-Check Patrol`, #1219 E) writes its acoustic
alert as the squad table's kind-less stimulus row (`Heard`, class `Unknown`, 20 m ahead of the
guard), so both guards read it, and runs the table's `Expire` once per frame in place of each
guard's own awareness tick.

`R2_UNBOUND_NOT_OFFERED` (#1293 R2, `-Check Witness`) continues C13's own mission, member and
witness after its march. The board's `DropCarrier` releases him with his body put 3 m up outside the
bake (`bound=False`); over at least 3 s of real ticks, with the mission a server for its board passes
(the shipped `IsServer` setter) so the claim ledger is live, the free member gets no reservation, no
`Objective(id)` lease, no probe and no retry stamp, and the break is his one `[UAT][Custody]` line.
Moved onto the lane, his retry binds him on the next tick (`event=bound, bound=True`, once) and the
board reserves him. Unbound again while reserved, by the seat's hold and hand-back
(`EnterShipHoldServer` then `LeaveShipHoldServer`, driven directly in one step), the record is
released on the board's next pass and not taken back. Emulated: the drop's trigger (the member stays
alive), the hole and the hand-back's order.

## Witness custody over links (#1271 S3b, `WitnessEscortChecks.RunLinkCustody`)

`-Check Witness` runs `RunLinkCustody` after `WitnessCaptureChecks`; the All path does not run it.
A real escort walks his own path onto an off-mesh link between two baked floors, and production
crosses it (`TickJump` -> `BeginLinkCrossing`, the Detour jump arm, because no ship owns the link) on
real 60 Hz frames, while the witness he took through `TryBeginCustodyServer` runs his own custody
brain every frame and his `LateUpdate` attachment runs as the player loop runs it (#1293 R2: nothing
carries him across). Each row prints `PASS #1271 S3b <row>`.

- L1: a 10 m rise. Custody held on every frame through the escort's landing + 3 s with no break, the
  witness on his seat on every frame (3 cm, the air included), on the far storey by land frame + 1.
- L1e: the same link landing 0.55 m inside the upper floor's eroded right edge; the same claims.
- L2: the escort killed mid-air, in both update orders. Custody held up to the kill, released on the
  kill frame with `cause=escortDead bound=True`, his body on navmesh within three frames, his state
  Hiding and never the escape run.
- L3: the round 3 replay (Vow, Player.log 59695 jump begin, 59871 `cause=leash leash=39.60`): the
  logged 47.82 m rise. Custody held and the witness on his seat through the begin + 3.2 s.

Fixture boundaries are the `WitnessCaptureChecks` NGO set, the escort's Unity callbacks and the
witness's `Start`/`Update` (their frames are driven by hand, in production order),
`SyncPositionToClients`, the diagnostics sink and the manifest's NetworkObject resolution. A released
witness's brain is not ticked further. The link, the crossing, the attachment, the release, the bind
and his reaction are production.

## Witness carrier rows (#1293 R2, `WitnessCaptureChecks.RunCarrierRows`, `-Check Witness`)

Both rows run first in `WitnessCaptureChecks`, on their own baked L (98 m up, 98 m across) with a
real mission, transport, members and witnesses, and print `PASS`/`FAIL <row>: ...`; a FAIL is
printed rather than thrown and fails the group once every row has printed (rule 8).

- `R2 A1b`: a real member takes a real witness inside `CustodyTakeDistance` and walks 150 m of the L
  (the bake's route less 5 m if shorter, never under 60 m; the metres are printed) under
  `ApplyAgentMoveSpeed` alone. Average body speed >= 3.0 m/s (first second excluded), the role term
  and `agent.speed` at his normal role speed, custody held and the witness on his seat every frame,
  no `event=broken`; then `LoadWitnessRecordServer` seats him: `Loaded`, `_custodyEscort` cleared,
  `IsPassenger`. Base (aed89b70) fails on the missing `CustodySeat` and the escort cap/leash.
- `R2 A1b-pursuit`: a live witness whose stand point has a static box inside the 0.32 m body capsule,
  an operator 22 m off on a complete route. `TryPickupApproach` must stand him with no refusal
  recorded, and a helper's `ResolveSquadFocus` must not be Search. Base fails with
  `refusal=no body fits on the sampled point`.

## Entrance gate revocation (#1233 S2, `EntranceTransferChecks.cs` section 9)

After the world-transfer lifecycle rows, `-Check Entrance` drives two real entrance tasks through
the production gate. A ShadowDrive record is registered Available in the doorway's far world (the
`DutyChecks` record boundary: `Records` enumeration is served from a fixture list), the task is
admitted and ticked to `Align` holding the doorway, and the record is then republished in the other
world, as a drop there would. The task must end `Failed reason=notMissionWorld` before `Perform`,
with no transfer and the column reservation released: (a) an entry from outside, (b) after an
admitted re-entry, an exit from inside. Each prints `PASS #1233 S2 (a) entry: ...` /
`PASS #1233 S2 (b) exit: ...`.

## Objective door and the mineshaft car hop (#874 N6, `ObjectiveDoorChecks.cs`)

`-Check Entrance` runs `BlacksiteObjectiveDoorChecks.Run` after the entrance transfer checks and
prints `PASS objective door (#874 N6)`. The source case is Vow seed 86393907 (2026-09-23 round 2).
The Payload cart sat in a NavMesh pocket that only the fire exit walks to. The squad kept the main
door, rode the mineshaft car into the caves 7 m above the pocket, and never had a complete path.

The scene bakes three islands around (-1600, 0, 1600): a top plaza, a bottom plaza 12 m below it
joined only by a fixture `MineshaftElevatorController` registered on a fixture round manager, and a
pocket 5 m below and 14 m beyond the bottom plaza that nothing joins. It asserts:

- The historical defect with no car on record: a plain path never joins the storeys, and the room
  graph refuses the top tile's hop down.
- With the car, the route service (`BlacksiteReachability.Route` for a member-less inside soldier, #1305 G1;
  it was `BlacksiteRouteEta.TryReachOnFoot`) walks one of the native adapter's own landings and
  on from the other, both ways, counting the shaft. A same-storey point is walked, not ridden. The
  pocket stays unreachable from the main door and reachable from the fire exit.
- The door choice's per-door reach (`ObjectiveReach`: none/walk/ride) and
  `BlacksiteEntrancePolicy.PrefersObjectiveDoor` pick the fire exit for the pocket objective and keep
  the main door for a cave objective.
- `BlacksiteSquadRoutePlanner.HopProven`, through the synthetic seam, proves the car hop and refuses
  the hop into the pocket.

Not covered here: `ChooseEntranceUpFrontServer` end to end. It needs a spawned mission's replicated
objective list, the squad director and a physical outdoor `MoonRoute`. The same-seed replay must
show `[UAT][Entrance] objective door check; choosing entrance id=1 ... reach=[id0=none, id1=walk:...]`
and the haul leaving by that door.

## Coupled portal transaction (#1233 S1, #1305 C2, `CoupledPortalChecks.cs`)

`-Check Entrance` runs `BlacksiteApproachChecks.RunCoupledPortal` after the objective door checks, on the Transport coupling
harness, and prints `PASS coupled portal transaction (#1233 S1)`. The two soldier rows use a doorway that is not a
vanilla shape: a 5 x 12 m plate at floor level is paired with the end of a 3 m catwalk 6.25 m up and 50 m away, whose
door faces along the catwalk, 90 degrees off the pair's approach. Both call the production
`TransferThroughEntranceServer` with the operator on the handle and his body already the coupling's (writer `Crossing`).

- `S1233_PORTAL_CROSSED`: the operator lands on the pair endpoint sample and the cart one handle length ahead of him,
  seated on the catwalk. The handle stays held, native sync publishes the operator once, both worlds flip, one
  `pair crossed` line is written and nothing is released; twenty-five further fixed steps keep the pair coupled. The
  replay is 2026-09-27 round 1 (`round1-adamance-payload.log:4462-4490`: `reason=unsupported`, six times over).
- `C2_PORTAL_BLOCKED_STILL_CROSSES`: a 1.2 m crate stands on the nominal landing. The pair still crosses: the cart
  stands on the nearest clear pose further along the exit lane (at most 1.5 m), the operator on the catwalk within
  2 m of the handle and still holding it, `IsOutside=true`, and nothing is released.
- `C2_PLAYER_EXIT_REPLAY`: playtest 2026-10-03 Adamance round 2 (`LogOutput.log:16553-16564`, where the cart stayed
  inside at (-7.45, -219.51, 66.78)), in the log's own coordinates. The host's own player, pushing, uses the inside
  main door through vanilla `EntranceTeleport.TeleportPlayer()` with every production `[HarmonyPatch]` on
  `EntranceTeleport` applied. The cart crosses with him and stays held, `IsOutside` turns true and `Cart hauled
  outside; delivery armed.` prints once. He then goes back in through the outside door: the cart comes back,
  `IsOutside` turns false and the line does not print again.

Not covered here: the witness-and-escort pair (WitnessEscortChecks W1 keeps its both-or-neither row), an exit whose
agent sample binds nowhere, a remote player through `TeleportPlayerClientRpc`, and any client view.

## Escorts take the carrier's door (#1233 S3, `EntranceTransferChecks.RunEscortDoor`)

Runs in `-Check Entrance` and prints `PASS escorts take the carrier's door (#1233 S3, #1305 G5 D17)`. The
source is 2026-09-27 round 2 (`round2-vow-shadowraid.log:13494-15052`): the carrier crossed out,
its escorts' follows became frozen crossing points and the recall sent them to an interior point.
Two synthetic plates 60 m apart carry TWO paired doors: the squad's (entrance 0, the director's
chosen door) and the carrier's (entrance 1), which is further from the escorts. A carrier holding a
Carried record and three followers stand inside. #1305 G5 (D17): only the first-ranked record-less
raider (EscortA) escorts; EscortB and the rear member sweep. One planner pass gives the escort a follow on
the carrier, which is issued its walk to its door (a follow needs a routed anchor, #1271 S2), and
neither sweeper a follow on it. The
carrier crosses out through entrance 1 by the production `TransferThroughEntranceServer` (which
records `NoteMemberCrossing`), is moved ten metres on and issued a leg ending where it stands (short
of the ship's deck strip, which would make it aboard; a path consumed at its own goal is still a
route in force). After one pass the escort still follows the carrier, under the carrier's open
attempt (its world change opens a new one, and a follow is its anchor's attempt),
`TryGetCrossingLink` answers entrance 1 and its recorded inside near side, and no goal is an
inside search, Rally or Board point; neither sweeper follows it. The planner's pass and the escort's
own decision core (`Brain.Tick`) then run on real frames (60 Hz, 40 s ceiling): the escort crosses exactly once
(#1305 G2, R16/R9: through the route service's door, no longer asserted to be the carrier's), and ends within
`FollowTrailMetres(1)` (the rank-1 slot's trail along the route, #1271 S2) plus `FollowBandMetres` of the carrier,
holding a follow on it again; still no sweeper follows it. The sweepers' loops are not run, so the rear member is
still inside when the recall is set: the record goes Loaded, the manifest's
`Returning` latch is set through its setter (the rule that commits it is not under test), and after
one pass every member holds a Board order to `Ship.BoardingLinkStart` in either world, the follows
have ended, and the inside member's link and in-world task goal are the squad's door (with no
follow left, the design's resolver answers the director's door, not the carrier's). Boundaries are
`Run`'s, plus the manifest's NetworkObject lookup as a map of the row's bodies and the record list
written through its backing NativeList and enumerated by index.

## Arrived inside, crosses on the leg (#1305 G2 R16, `EntranceTransferChecks.RunArrivedInsideCrossesOnLeg`)

Runs in `-Check Entrance` after the escort row and prints `PASS #1305 G2 (R16) ArrivedInsideCrossesOnLeg: ...` with each
member's decision distance, the frame he reached the hand-off band, the frame from which he held the Entrance owner,
and his transfer time. The source is M7 (playtest 2026-10-04 R3, mineshaft Shadow Raid): after boarding opened, members
3 and 4, inside on the recall's Board order, stood about 154 s at slots 1.35 m from the inside main entrance with zero
brain decisions, because only the order's decision crossed (the inside branch of `UpdateExtractionRoute`, 4.72 m out at
its decision). R16: a transition belongs to the leg, not to the order.

`RunEscortDoor`'s two plates and one paired door, the squad's, at `insideMain`; the two members stand 4.72 m out on the
log's bearings to their slots (m3 (-1.18, 0, +0.66), m4 (-1.27, 0, +0.45) from `insideMain`), outside
`BlacksiteCombatPolicy.CanBeginEntrance`'s band. The record goes Loaded, `Returning` is set through its setter and one
planner pass gives both the Board order to `Ship.BoardingLinkStart` outside. Each member takes one real decision on his
own `Brain.Frame` (the commit, out of band), and from then on his decision admission is closed (a prefix answers
`BlacksiteSoldierBrain.Admitted` false) while he runs the real server frame: `Navigator.TickMaintenance`, then
`Brain.Frame`, which then only continues the committed action (the coordinator's `TickActiveInteraction`, the order's
facing). Closing the admission instead of stepping those ticks by reflection keeps `Brain.Frame`'s own order; with no
decision, a crossing only the order requests never happens. The row fails if any frame finds a member who has reached
the band inside, his route continuing outside, with neither an active Entrance task nor a transfer (the message names
the member, the frames stood and `no Entrance owner`), if he never reaches the band, or if he is not outside by one
transfer within 10 s of frames. Expected red on the base (`f7271c8c`: the order's goal is the inside link and only a
decision crosses) and under the mutant that restores the order's inside crossing request in `UpdateExtractionRoute`.
Boundaries are `RunEscortDoor`'s plus the closed admission.

## Off-mesh door enters (#1305 G2 R16, `EntranceTransferChecks.RunOffMeshDoorEnters`)

Runs in `-Check Entrance` after `ArrivedInsideCrossesOnLeg` and prints `PASS #1305 G2 (R16) OffMeshDoorEnters: ...` with
the route verdict at the start, when the entrance task was created and when the transfer landed. Vertigo's main entrance
(`EditorChecks.OffNavEntrance`'s geometry, rebuilt): the outside navigation stops short of a continuous physical floor and
the door's outside anchor stands 1.57 m past the measured navmesh edge, with no navigation within 1.5 m of it. Since #1305
G2 the crossing exists only as the route's leg, so `BlacksiteReachability.Route(..., goalOutside: false)` must answer an
Entrance transition for that anchor. One outside baton raider (`UsesBaton` answers true so the planner's duty is
Infiltrate, `Run`'s boundary) is planned onto Infiltrate, whose destination is the door's inside side, and then runs only
his own frames (`TickMaintenance` + `Brain.Frame`, 60 Hz). The row fails if no entrance task is created, if any entrance
task's reason is not `route entrance` or `TryUseBestEntranceTeleport` runs, or if he is not inside after exactly one
transfer within 10 s of frames. The failure message names the route verdict (`Reach`, `Gap`, `Next.Kind`, `Next.Entry`)
from his body at the start and at the end, plus the last diagnostics lines. Boundaries are `RunPlannerMark`'s, plus
`UsesBaton` and the captured diagnostics.

## Vanilla parity on real interior tiles (#874 S0, `ParityChecks.cs`)

`-Check Parity` (and the end of `-Check All`) runs `BlacksiteParityChecks.Run`. It asks one question
per tile and frame rate: does the production soldier reach the places a vanilla `NavMeshAgent`
reaches, in at most 1.25 times its time? Tiles, in order: `HallwayCorner` (the round-4 pipe corridor),
`LargeForkTileB` (the round-3 TopOfElevator island), Toystore `AtHallwayT` (the overhead-beam corridor)
and `AtHallwayS` (the floor-level beams), the Mansion `KitchenTile` (5 AINodes) and the Mineshaft
`MineshaftStartTile` (17 AINodes); rates 30, 60 and 120 fps (`Time.captureDeltaTime`).

Rows, one per tile and rate:

```
Parity/<Tile> header: source=... boundary=[...] sources=<n> triangles=<n> links=<n> nodes=<n> targets=<n> start=<x,y,z> [island=...] evidence[<collider>]=... order=<target|...>
Parity/<Tile>/<fps>fps setup: arrival=<m> ... pace speed=... acceleration=... angularSpeed=... issuer=duty:Sweep
Parity/<Tile>/<fps>fps: PASS targets=<n> maxRatio=<r>
Parity/<Tile>/<fps>fps: FAIL <k> of <n>
  target=<name> mechanism=<token> soldier=<s or DNF> reference=<s>
    ended=still|timeout|late at=<x,y,z> owners=<token:frames,...>
    evidence=<first refusing line of the leg: a [UAT][MotionRequest] answered Blocked/Unreachable; else its last [UAT][MotionRequest]>
    derivedFrom=<the line (or "stallOwner <token> x<frames>") the mechanism was derived from>
    trace=<each distinct line of the leg in order of first appearance, with " x<count>" when repeated: for noPath every line (up to 40)>
    path=<the sample's path state; noPath only>
  skipped:<reason> target=<name>
Parity/<Tile>/*: UNRESOLVED <reason>
```

`mechanism` names the cause, not the symptom. It is derived from every `stallOwner` token the leg
carried (read every frame through the builder the `[UAT][Motion]` line prints from,
`BlacksiteNavigator.BuildMotionSample` and `BlacksiteMotionPolicy.Describe`) and every line the leg
logged, in this order:

1. `noPath` when a `[UAT][MotionRequest]` answered `Blocked` or `Unreachable`, or when the soldier
   never arrived and its last sample's path is `Invalid` or `none`;
2. the leg's most frequent other token (never `moving` or `stalled`; #874 S4's seven owners);
3. `slow:<soldier/reference>`.

`owners=` is the whole tally, and `derivedFrom=` shows the line (or token) the mechanism came from.
A log line names its blocker only by collider name (`Cube`, `Collider`), so when `evidence=` or
`derivedFrom=` says `blocked by <name>` the fixture appends ` blocker=<hierarchy path>`: among the
tile's active colliders of that name, the one whose bounds lie nearest the point the line gives (the
refused request's `at (...)`).
`nearestOf=<k>` says how many share the name, and `propSet=<host>:<candidate>` names the kept prop-set
candidate the collider belongs to.
The pass criterion is arrival inside 1.25 x the reference time without a stationary spell over
4 s. The soldier leg is watched longer than that so its mechanism can show: it ends on arrival (a
late arrival is `late`), after more than 4 s below 0.2 m/s (`still`, the soldier's own 1 s measured
speed), or at 1.25 x the reference time plus 4 s (`timeout`). The arrival radius for both actors is
the soldier's `arrivalFloor` plus 0.25 m. The reference arrives only along its own complete path
(`!pathPending`, `pathStatus == PathComplete`, `remainingDistance` within the radius), never
through the radius around a point its path does not reach. The group throws after every tile and rate has run if any row failed;
an UNRESOLVED tile does not fail it. A tile whose setup throws (a missing sidecar, the bake) is the
row `Parity/<Tile>/*: FAIL harness <exception>`, and the tiles after it still run. The header's `evidence[...]` entries give the bounds of the
colliders the playtest named (HallwayCorner `Collider (7)`/`(8)`, Toystore `Beam (7)`/`(8)`/`(20)`,
LargeForkTileB `GeneratorBox`) and the nearest bake point to each. The hit capsule's vanilla
`EnemyAICollisionDetect.OnTriggerStay` is skipped: it asks for an `Enemy` tag this project does
not define, and there is nothing on these tiles for it to touch.

Targets start with the named ones that put the soldier where the playtest evidence stood, then the
tile's AI nodes in name order, then up to 20 in total from a fixed 2 m grid over the tile (each point
sampled within 1 m). Grid points are taken farthest-first from every earlier target, ties in grid
order, never within 2 m of one, and only with a complete path from the start. The named targets:

- HallwayCorner walks the corridor doorway to doorway, as round 4 did. `door:<name>` is the bake
  point within 1.5 m of a DunGen doorway transform (`HallwayConnector`, `HallwayConnector (4)`; the
  Doorway components are dropped by the extraction, the transforms stay) stepped 0.75 m into the
  tile along -forward. The tile starts at `door:HallwayConnector`. It walks `door:HallwayConnector (4)`,
  `door:HallwayConnector` (back), then `door:HallwayConnector (4)#2`, `corner:SW` and
  `door:HallwayConnector (4)#3`, so the corner is walked from the second doorway and back. `corner:SW`
  is the bake point within 1 m of the floor-level midpoint between the two pipes' bounds centres.
  Then `pipe:Collider (7)@near` and `pipe:Collider (8)@near` (the bake point nearest the pipe's bounds
  centre on the start side, with a complete path from the start), then the nodes and the fill. The
  header prints each doorway's world position and forward, the corner point asked and sampled.
  Every tile's header prints `levelGeometry=<n>/<m>`: of its m enabled colliders, the n the production
  `BlacksiteClutterObstacle.IsStaticLevelGeometry` (the gate of `BlacksitePhysicalStep`'s `Steppable` arm) calls level
  geometry; each `evidence[...]` collider adds its own `static=` (`gameObject.isStatic`) and `levelGeometry=`.
- LargeForkTileB: `link:<MeshLink name>@end` for each authored link whose end is an island end, and
  `island:beyond`, the other end of each link with one island end whose other end lies below it (a
  drop off the island; links are bidirectional, so either authored end may be the island one).
  `island:beyond` is walked right after the first `link:` target, because walked back to back the
  reference arrives at one link end inside the next one's arrival radius (`skipped:atStart`).

The first node, sampled onto the bake, is the start (HallwayCorner: its first doorway); every later
leg starts where the reference arrived on the previous one. A fill target closer to that point than
the grid spacing (2 m) plus the arrival radius is `skipped:nearStart(<m>)`, because a leg that short times the soldier's
think tick, not a mechanism. Named targets (`door:`, `corner:`, `pipe:`, `link:`, `island:`) are
exempt; one inside the arrival radius is `skipped:atStart(<m>)`, because it is no leg at all, and
one with no complete route from the leg's start is `skipped:unrouted(<status>)`, the rule a fill
sample already passed from the tile start. A target the reference cannot reach in 60 s, or has no
complete path to, is `skipped` for both actors; a route skip names the leg start (`from=`) and the
nearest bake point to it (`mesh=<point>@<m>`). The header's `order=` lists the targets in walking
order. The reference counts as arrived only off any link (`!isOnOffMeshLink`), so the next leg never
starts in the air. The reference walks the whole tour first, on the tile's own navmesh (in vanilla
nothing carves it). The soldier then walks the same legs, each in four steps:

1. The attempt. The member stands at the previous leg's end until its own reissue clock allows an
   issue (a throttled request adopts nothing). The fixture then calls `Navigator.NoteDutyAttempt` (the
   duty board's own per-attempt call, `BlacksiteSquadPlanner.BeginDutyAttempt`) and issues the leg's goal where the member stands
   (the previous leg's end); that request adopts the attempt as a new route generation. The leg log
   names the attempt request's answer (`attempt=<result>/<reason>`); an attempt it did not adopt shows
   `gen=<a>><a>` and is adopted by the measured request in step 4.
2. The placement. `TryTransferTo` puts the member at the leg's start, the point the reference started
   it from (it binds the agent there or moves nothing; the guard in step 3 reads where the member
   stands). The transfer is the fixture's, not production's: it resets the agent's path, so the fixture
   forgets the issued-destination record the first request left (`ForgetIssuedDestination`, the reset
   `NoteWorldChanged` makes because the record was measured from a place the member no longer
   stands in) and the member stands until its own reissue clock allows an issue.
3. The guard, before any measured frame or arrival test. The member's actual position must be on
   the navmesh (the nearest bake point within 0.1 m) and within 0.25 m of the leg's start across the
   floor; otherwise the leg is `skipped:startOffMesh(<m>)` or `skipped:startDisplaced(<m>)`, and
   is not measured. Every leg logs `Parity/<Tile>/<fps>fps leg target=<name> from=<start>
   placed=<actual> startDelta=<m> gen=<a>><b> attempt=<result>/<reason> onMesh=<m>`.
4. The measured leg. The goal is issued again from the placed start, the clock starts, and only
   then does the arrival test run.

Every row header carries `maxStartDelta=<m>` over its measured legs, and every failing leg prints
`gen=<at start>><after the first request>><at end> startDelta=<m>`.

HallwayCorner runs one more row after its three rate rows, `Parity/HallwayCorner/squad4` (#874 S1),
on the same tile, bake and link ends. It asks whether four soldiers released together walk the
corridor as four vanilla agents do; one soldier alone walks it clean, but round 4 had four raiders
vetoed by `Collider (7)`/`(8)` at the inner bend. At each of 30, 60 and 120 fps four start slots
stand 0.5 m off the tile start in x and z, each sampled onto the bake within 1 m: the bodies are
about 1 m apart, touching at the soldier agent's 0.45 m radius, on purpose. Four reference agents
(built as the rate rows' reference) are warped to the slots, activated together and sent to
`door:HallwayConnector (4)` in one frame, then from wherever they stand back to `door:HallwayConnector`.
Each arrives by the rate rows' rule, and a leg's reference time is its slowest agent's. Then four
production soldiers (`MemberIndex` 0 to 3, `ParitySoldier<i>`) are placed on the same slots through
`TryTransferTo`, and each leg gives all four `NoteDutyAttempt` and the goal in one frame, in member
order. Every frame each member runs `LateTick` then the motor ladder. An arrived member keeps its
`LateTick` and stands as a body the others avoid, but asks nothing more. A member ended `still`
keeps driving at its goal, and its tally is closed. A member that did not arrive on leg 1 still gets
the leg-2 goal where it stands. A member-leg passes when the soldier arrives within 1.25 x the
leg's slowest reference time without a `still` spell. The leg ends for all four at 1.25 x that time plus 4 s
(`timeout`). Each failing member-leg is a sub-line in the rate rows' format, with the member first.
Its mechanism, `evidence=`, `derivedFrom=` and `trace=` are read only from the lines carrying its
own `member=<i>` token, and lines with no member token count for every member:

```
Parity/HallwayCorner/squad4 setup: fps=<n> arrival=<m> (...) slots=<x,y,z|...> pace speed=... issuer=duty:Sweep deltaTime=...
Parity/HallwayCorner/squad4 leg fps=<n> target=<name> squadReference=<s> references=<s|s|s|s> soldiers=<s or DNF|...>
Parity/HallwayCorner/squad4: PASS legs=2 members=4 rates=30|60|120 maxRatio=<r>
Parity/HallwayCorner/squad4: FAIL <k> of <member-legs> worst=<fps>fps
  rate=<fps>fps
  member=<i> target=<name> mechanism=<token> soldier=<s or DNF> reference=<squad s> (own reference <s>)
    ended=still|timeout|late at=<x,y,z> owners=<token:frames,...>
    evidence=... / derivedFrom=... / trace=... / path=...
  skipped:<reason> rate=<fps>fps
Parity/HallwayCorner/squad4: UNRESOLVED <reason>
```

`worst=` is the rate with the most failing member-legs (the lowest on a tie). The row is UNRESOLVED
and does not fail when a doorway target is skipped (its reason and `target=`), when a slot does not
sample (`noSlot(<i>)`), or when no rate failed and a rate's reference tour could not finish:
`referenceTimeout member=<i> leg=<name>` (not arrived in 60 s) or `referencePath<status> member=<i>
leg=<name>`, the first such reason heading the row. Such a rate is a `skipped:` line and is not
measured; a failing rate still fails the row. The
boundaries are the round's shape, not the rate rows': the bodies start 1 m apart, each kind avoids
its own peers (the references each other, the soldiers each other; the two kinds never walk
together), and nothing is placed between the legs (no attempt boundary, no warp, no start guard).
The soldiers are not network-spawned, so they share `NetworkObjectId` 0, and a
`LogRateLimited` line keyed on it is
printed for the first member that logs it inside the window, not once per member.

#1293 R3 (A1(c)) `PARITY_DECISION_SEQUENCE`: each tile prints `Parity/<Tile>/decisionSequence` after
its rate rows, and HallwayCorner prints `Parity/HallwayCorner/squad4/decisionSequence` after the squad
row. Each one records, per member and leg, the ordered decisions the fixture answered. An entry holds
the `RequestDecision` causes production raised since the previous answer (`fixture` for the leg's own
request) and the `goal=` the answer requested. Causes still pending at the leg's end close the
sequence as `unanswered <causes>`. The row passes when every member-leg's ANSWERED sequence is the
same at 30, 60 and 120 fps, each rate compared with the lowest rate that ran the leg. A failure names
the member, the leg, both rates, the first divergent decision index and both entries, with each
entry's leg time, which is printed but never compared. The unanswered tail is printed per rate as
`unanswered (not compared):` and never fails the row. It is whatever was pending at the fixture's own
frame-quantized leg end (a 3D radius, not production's horizontal arrival), so whether a
position-sampled event lands before that cut depends on the rate. A leg one rate skipped is listed
as `uncompared:`.
Every sequence at every rate is logged in full, so a cause that comes from a clock (a monitor's
Outcome) is visible rather than filtered. The existing rate and squad verdicts are unchanged.

#874 S4 measured this row on both obstacle-avoidance qualities. With `MedQualityObstacleAvoidance`
the rear member of the bunched start read `slow:1.27` at 120 fps on leg 1 (`Throttled reason=interval`
was its only line, a re-issue of the goal it was already walking, not the cause); with the reference
agents' own `HighQualityObstacleAvoidance` the same leg reads 1.12, inside the bound at every rate.
`ConfigureAgent` therefore uses the reference quality, so the two kinds walk the bend on one
avoidance rule.

What is production: the `BlacksiteSoldierVanilla` prefab from the contracts bundle, with the agent
values, rig contract, hit and body colliders that `ContractAssetLoader.PrepareBlacksitePrefab` gives
it; `Navigator.Bind`, `ConfigureAgent` and `EnsureInteractions` as `EnsureRuntimeComponents` calls
them; every frame, `BlacksiteSoldierAI.Update`'s motor ladder in order (`MeasureActualMovement`,
`TickMaintenance`, `TickWorldLadder`, `TickJump`, `ApplyAgentMoveSpeed`)
and `LateTick`, so the link crossing and the navigator's corridor ring run. The bake is `RoundManager.BakeDunGenNavMesh`
by value, which is `NavMeshSurface.CollectSources` with `collectObjects = Children`: the tile's active,
enabled `NavMeshModifier` markups and `NavMeshModifierVolume` boxes on the baked layers for agent
type 0, `CollectSources(tile, 35072, RenderMeshes, area 0, no generated links, markups)`, every source
whose object carries a `NavMeshAgent` or `NavMeshObstacle` removed (the surface's ignore defaults), then
the volumes as `ModifierBox` sources; agent type 0 settings with radius 0.35, height
1, slope 55.9, climb 0.8, min region 2, no voxel or tile override, no height mesh, over the tile's
renderer bounds plus 5 m. The header's boundary prints `markups=`, `volumes=` and `ignoredSources=`.
The production reads the project's agent-type-0 settings (`BlacksitePhysicalStep` its climb), and this
project's are not the game's, so the group writes the game's radius, height, slope and climb into the
project's first agent settings (`ProjectSettings/NavMeshAreas.asset`, `m_Settings[0]`) for its own run and restores the
previous values when it ends; every header prints `projectAgent0=<radius>/<height>/<slope>/<climb>` as the
runtime reads it. `BlacksitePhysicalStep.StepClimb` caches the climb it first reads, and an earlier
group in `All` fills that cache with this project's 0.75, so the group clears it (`_stepClimb = -1`)
after writing the game's settings and again at its end; every header prints `stepClimb=`, the value
the production step reads.
`StartOfRound.collidersAndRoomMaskAndDefault` is the vanilla 1107298561 for the run and is restored.
The `LargeForkTileB` header asserts the island: a link end over TopOfElevator with no complete path
from the start while every authored link is deactivated is an island end, and with the links active
each island end must have a complete path. At least two island ends are required.

Fixture boundaries:

- The decision is the fixture's. The member holds one goal, the target. The duty board's own request,
  `SetDestinationThrottled(goal, issuer: "duty:Sweep")`, is made at leg start and again on each
  `RequestDecision` the member raises outside the fixture's own call. The brain, planner and
  mission are not built.
- `LateTick` for a frame runs at the start of the next frame's step, before anything else of it.
- The actors walk one at a time. The idle one is off: the soldier's agent is disabled, the
  reference's GameObject is inactive. The soldier reaches each start through
  `BlacksiteNavigator.TryTransferTo`.
- The reference is a bare GameObject with a `NavMeshAgent` at Unity defaults (agent type 0,
  `autoTraverseOffMeshLink` true), except `speed`, `acceleration` and `angularSpeed`, which are copied
  from the soldier's configured agent.
- Ripped tiles (`PrepareInteriorTiles.py`) keep only GameObject, Transform, MeshRenderer (with
  `m_Materials: []`), MeshFilter, Mesh/Box/Sphere/Capsule colliders (physic material cleared),
  OffMeshLink, NavMeshObstacle, Rigidbody (all kinematic on these tiles) and Animator (controller and
  avatar cleared), the last two because `IsStaticLevelGeometry` reads them. MonoBehaviours are dropped; what the fixture needs of four of them
  comes back by value: the ProBuilder meshes (below), the `NavMeshModifier`/`NavMeshModifierVolume`
  values in `<Tile>.modifiers.json` (object path, enabled, affected agents, area, and the markup
  flags or the volume's centre and size), the DunGen `LocalPropSet` choices (below), and the DunGen `Tile` on the root, which the fixture adds
  (`dunGenTile=added`; the Toystore tiles keep the bundle's, `dunGenTile=bundle`) because every tile of
  a live dungeon has one. The ripper prints the modifiers' default affected-agents list, every agent
  type, as `ffffff/f`; the extraction reads that as every agent type. `AINode`-tagged objects become `FixtureAINode<n>`, and every tag is `Untagged`. The live
  dungeon keeps its NavMeshObstacles: `RoundManager`'s bake ignores them, then the carving ones cut
  the mesh at runtime. The fixture does the same on every tile, the Toystore tiles included: the bake
  collects render meshes only, and the fixture waits the obstacles' `carvingTimeToStationary` after
  adding the data before it samples targets. When a tile has enabled obstacles the header's boundary
  prints `obstacles=`, `carving=`, `baked=` and `carved=` (triangles), and per carving obstacle
  `carve[<name>]=<centre> size=<world size> surfaceInside=<before>><after>`: whether the navmesh has
  surface inside the obstacle's box before and after the carve. The extracted carvers
  (`DontSpawnPropsInArea` on LargeForkTileB, the two counter `Cube`s on KitchenTile) all read `no>no`
  and leave the triangle count unchanged: none of them overlaps walkable surface. The Toystore tiles
  have no active, enabled obstacle. The Toystore tiles' AI nodes are found by name, because the
  bundle's tag index does not resolve in this project.
- DunGen's `LocalPropSet` keeps `PropCount` of its candidates at generation and destroys the rest,
  so a ripped tile holds every candidate at once, a layout the game never generates. The extraction
  writes each set to `<Tile>.propsets.json` (host path, enabled, `PropCount` min and max, candidate
  paths in authored order), and the fixture makes one fixed pick per set over its distinct objects (a
  weighted table can list one object more than once; a "nothing" entry is one choice): the first
  `PropCount.Min` of them in authored order, or the first `PropCount.Max` when Min is 0 (so an optional
  set still stands its props); every other one is deactivated. Sets run parents first, and a set whose
  host is disabled or already inactive does not run (`notRun(...)`), as DunGen only processes active
  ones. The boundary prints `propSets=<n>` and `pick[<host path>]=<survivors>(<min>..<max> of <k>[/<n> entries])`
  per set, the survivors read back from the hierarchy after the pick. `GlobalProp` objects (`globalProps=<n>(kept)`) are all kept: how many survive is a
  dungeon-wide prop-group count that one tile cannot make. `RandomPrefab` spawners do not occur on
  these four tiles.
- The facility rooms are ProBuilder meshes: HallwayCorner `Mesh`, LargeForkTileB
  `ComplexFactoryRoom` and `BackDoorWall`. Their MeshFilter and MeshCollider are empty in the
  shipped prefab too, because `ProBuilderMesh` rebuilds both at runtime from its own serialized
  positions and faces. The extraction copies those positions and face triangles by value into
  `<Tile>.probuilder.json`. The fixture puts the same triangles on the same MeshFilter and
  MeshCollider before the bake. The header lists them as `probuilder=`.
- Toystore: `AtHallwayT` keeps only `ArrangementA` (overhead Beam (7), Beam (8)) and `ArrangementD`
  (Beam (20)) active under `Arrangements`. `AtHallwayS` keeps `ArrangementC` (Beam (7) at y 0.15)
  and `ArrangementD` (Beam (8) at y 0.17). Every `Blockers` child is off. This stands in for DunGen's
  `LocalPropSet` choice. The header lists the beams that are live. Neither tile is a container
  asset of the bundle. Each loads as a dependency of the bundle's DunGen tile sets
  (`LoadAllAssets`), and the fixture takes the root GameObject of that name.

Run it (Unity takes several minutes; RunNative allows this group, and All, 20 minutes):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/BlacksiteLandingCombatChecks/RunNative.ps1 -Check Parity `
  -ProjectDirectory <artifactsRoot>\project -CompanyAssembly src/Y4NGZCompany/bin/Debug/Y4NGZCompany.dll `
  -CoreAssembly src/Y4NGZCore/bin/Debug/Y4NGZCore.dll -ShipBundlePath runtime-assets/blacksite-ship.bundle `
  -ContractsBundlePath runtime-assets/lgucontracts.bundle -EquipmentBundlePath runtime-assets/blacksite-equipment.bundle
```

`-InteriorTileSource` (default `C:\Unity\Projects\LethalModAssets_v2\AssetRipperOutput\ExportedProject\Assets`)
is the ripped vanilla project. It is read-only: `PrepareInteriorTiles.py` writes the four tile prefabs,
their meshes, the ProBuilder and modifier sidecars and `inventory.json` (nodes, links, obstacles,
markups, volumes, colliders and ProBuilder meshes per tile, and the Mansion/Mineshaft choice) into `<ProjectDirectory>/Assets/InteriorTiles`,
never into the worktree when `-ProjectDirectory` points outside it. The default project is the repo's
shared native fixture `<artifacts>\<Repo>\_fixtures\native` (`artifacts-root.ps1 -Fixture native`), outside
the worktree. RunNative holds its `.lock` for the run and copies every top-level file the run wrote
(`results.txt`, `unity.log`, evidence and `-uat.log` traces) to this worktree's own
`<artifacts root>\native\<UTC>`; an explicit `-ProjectDirectory` is the caller's to lock.
`-InteriorBundlePath` (default: the Test 3 Gale profile's
`Magic_Wesley-WesleysInteriors/toystoreinterior.lethalbundle`) is only read. RunNative runs the
script with `python`, else `py -3`. When the ripped project or Python is missing, RunNative warns
and passes `-interiorTilesUnavailable <reason>`, and the four ripped tiles print UNRESOLVED with that
reason (a previous run's extraction in the project is not used); a missing bundle leaves the
Toystore tiles UNRESOLVED. Either way the run goes on.

## Cart routes and the Payload spawn (#1262 P1, #1271 D1, #1283, #1305 C1 (D6), #1305 H2 (R22), #1305 J1 (R26), `PayloadCartRouteChecks.cs`)

`-Check CartRoutes` runs `BlacksiteParityChecks.Run(cartRoutesOnly: true)`: `RunCorridors`, then
`RunLinkDetour`, then the `LargeForkTileB` pit links. The group sets `StartOfRound`'s
`collidersAndRoomMaskAndDefault` to the vanilla 1107298561, the mask `PayloadCartRoute`, the
placer's clearance grid and gates and the anchor probes read. Every scene is layer 8 boxes baked
with the vanilla agent (radius 0.35, height 1, slope 55.9, climb 0.8).

`RunCorridors` puts `PayloadCartRoute.Prove` to a 12 x 24 m floor: `ClearRoom` and
`UnbakedBarrierDetour` (round an unbaked 7 m barrier) accept; `BlockedGoal`, `NarrowDoorway` (an
unbaked doorway at 0.8 of the chassis width) and `BlockedStartNearGoal` refuse. `WideBentCorridor`
accepts a 4 m L round a baked wall. It then runs the fourteen rows below. Each of the ten placer
rows (`VowRound1`, `TitanRound1`, `Level1FlowRound1`, `AllRoutesRefused`, `NoFitAnywhere`,
`NoFitEvenAtTheDoor`, `PastTheTileCap`, `MarchRound2Band`, `VowLibraryProofGate`, `RendRound2`),
`Seam` and `SlopeLeg` runs on its own and logs `FAIL CartRoutes/<row>: <reason>`, so one failure
does not hide the next; the group throws once after all of them. `VowRound1` runs first; `Seam`,
`SlopeLeg` and `RendRound2` run after `VowLibraryProofGate`.

#1305 J1 (R26): a leg between two route corners is a `link` only where the path leaves the walkable
NavMesh (`PayloadCartRoute.LeavesMesh`), which a Unity path does only across an off-mesh link. The
link rows' scenes therefore prove their void with the fixture's own physics test, never the
production detector: both corners sample onto the NavMesh, and a straight leg between them has at
least 0.4 m with no layer 8 floor within 2 m under it (`FloorlessRun`, sampled every 0.05 m).

### The Payload spawn (#1271 D1, #1305 C1 (D6), #1305 E1 (R13), #1305 H2 (R22))

Lawson's D6: the cart always spawns. #1305 H2 (R22): the route proof is a gate. The spawn asks the
haul's own oracle, `PayloadCartRoute.Prove` from the pose to the main door on the soldier mask, and
a ranked pose spawns only if it proves. Every scanned tile's fitted pose is ranked by a NavMesh walk
from the main door (`EntrancePathDistance`): poses that walk is complete to (`Walkable`) first, then
poses at least `PayloadCartPlacer.MinEntranceWalkMeters` (25 m) out. #1305 D18: then by entrance-walk
band, 60-120 m (`in`) first, past 120 m (`deep`) next, short of 60 m (`shallow`) last; rooms before
transit tiles; then the walk nearest 90 m (the band centre) first, ties to the tile name. The band
is a preference; the proof is the gate. A tile's best fitted rectangle goes to `IsPusherStandClear`
and then to the proof, whose own sweep is the one clearance test: a refusal at the standing pose
burns the rectangle and the tile refits; any other refusal is the tile's one route verdict and
spends it. Every ranked tile is proved, with no cap (`MaxRouteProofs`, 8, is only the per-call
slice budget), then the main-entrance room (the entrance tile nearest the main door, never
ranked). The first proved pose that wins its claim is placed (`Source` `clearance-scan`, or
`entrance-room` for the main-entrance room). If none proves, the last resort is the main-entrance
room's first fitted rectangle (`entrance-room`), else a measured floor point in it
(`entrance-floor`), asked `Prove` once: the only pose that may spawn unproved. The placement reports
`RouteProved`, `RouteProofs` (every `Prove` call) and `RouteRefusal`. Each tile is a `GameObject`
with a `DunGen.Tile` whose bounds are its renderers', named so `TileRoomClassifierRuntime` reads a
room or a hallway.
The placement is the production `PayloadCartPlacer.ResolveForTiles`, which never returns null, and
the order is its `RankedScans`. The main door is the squad's insideMain resolver
(`MoonEscalationState.FindInsideMainEntrancePosition`); each row's premise asserts it answers the
row's `FixtureEntrance` (entrance 0, inside). `InteriorAnchorService.ResetRunState` runs before
each placement and after each row, and every claim is released. The rows' wrapper resolves members
newer than the base (`RankedScans`, the route fields) at first use, so `VowRound1` runs on the base
placer and fails there on its first assertion (the placed pose's own proof).

- `PASS CartRoutes/VowRound1: tile='SmallRoom2(Clone)' source=clearance-scan pos=(..) proved=1/<n> order=..; SmallPillarRoom route noCartRoute:link at (-9.7,-225.8,132.0) to (12.1,-225.8,132.0)`
  (#1305 E1 (R13)). Vow round 1 of the 2026-10-03 playtest (Level1Flow, LogOutput.log 3052-3056:
  the cart in `SmallPillarRoom(Clone)` at (-33.7,-225.8,146.9) yaw 0, `entrancePath=27.4m
  entrance=fire`; 8981: every haul refused `noCartRoute:link` at (-9.7,-225.8,132.0) to
  (12.1,-225.8,132.0)), replayed in world coordinates with floor tops at
  y -225.8: `StartRoom(Clone)` x -16.4..-0.4, z 58..74 with the main door (entrance 0, inside) at
  (-8.36, -225.8, 65.89) (the log's door stands on a 6.3 m rise, y -219.46, which the scene does not
  model); `SmallRoom2(Clone)` x -14.4..-2.4, z 74..86 through a 4 m doorway north of it; floor that
  is no tile: a passage x -0.4..11.6, z 62..70 out of StartRoom's east doorway to a corridor
  x 11.6..16.4, z 62..136, a strip x -36..7.55, z 128..136 across a void from the corridor, and a
  fire hall x -56..-41.7, z 136.4..158 with the fire exit (entrance 1, inside) at
  (-51.98, -225.8, 154.73); `SmallPillarRoom(Clone)` x -41.7..-25.7, z 136..157.8 with a 4 m doorway
  south onto the strip and one west into the fire hall. One walkable-area link joins exactly
  (-9.7, -225.8, 132.0) and (12.1, -225.8, 132.0). Premises: both corners sample onto the NavMesh
  with the void between them (no floor under at least 0.4 m of the leg); SmallPillarRoom is at least
  25 m from the nearest entrance, the fire exit (the log's pre-rank); `Prove` from the log's pose
  refuses `noCartRoute:link` at the log's corners (within 0.3 m); SmallRoom2's centre proves. The
  first assertion, which reads only base members, is that the placed pose's own `Prove` to the main
  door passes; then the tile is not SmallPillarRoom, and `RouteProved` with `RouteProofs` >= 2. Last
  premise, by `RankedScans`: SmallPillarRoom (past the link, far tier) ranks before SmallRoom2
  (near tier), so the proof, not the pre-rank, decides.
- `PASS CartRoutes/TitanRound1: tile='StartRoom(Clone)' source=entrance-room pos=(..) yaw=.. proved=1/<n> order=..; SmallStorageTile route noCartRoute:link at (-8.5,-213.4,85.2) to (3.1,-213.4,87.2)`.
  Titan round 1 of the 2026-10-03 playtest (LogOutput.log 4221-4224: `PAYLOAD_SPAWN none
  scannedTiles=58 refused=88 reason='SmallStorageTile(Clone)' noCartRoute:link at
  (-8.5,-213.4,85.2) to (3.1,-213.4,87.2) ...; no cart this round`, Blacksite skipped), replayed in
  world coordinates with floor tops at y -213.4: `StartRoom(Clone)` x 2.2..20, z 82..92.4 with the
  main door at (16, -213.4, 87.2); the corridor `HallwayTileTypeB(Clone)` x -12.4..-7.6, z
  58..103.8; west of it, each through a 4 m doorway, `SmallStorageTile(Clone)` x -24.8..-12.4,
  z 79..91.4, `TallServerRoomTile(Clone)` z 91.4..103.8 and `CentreRoomTile(Clone)` x -28.4..-12.4,
  z 58..74. A 9.8 m void separates the corridor from StartRoom, and one walkable-area link joins
  exactly (-8.5, -213.4, 85.2) and (3.1, -213.4, 87.2). Premises: both corners sample onto the
  NavMesh with the void between them (no floor under at least 0.4 m of the leg); the three rooms
  head the order, each at least 25 m out, and `Prove` from SmallStorageTile refuses
  `noCartRoute:link` at those two corners (within 0.3 m). #1305 E1 (R13): every ranked pose's proof refuses the link,
  so the cart spawns in the main-entrance room StartRoom (`entrance-room`) with `RouteProved` and
  `RouteProofs` >= 4, and `Prove` from its own pose passes.
- `PASS CartRoutes/Level1FlowRound1: tile='DoubleDoorRoom(Clone)' entrancePath=<d>m pose=(..) proved=1/<n>`.
  Round 1 of the 2026-09-29 playtest (Collateral, Level1Flow, Player.log 4686-4700) in miniature
  around (0, 0, 300): `StartRoom(Clone)` holding the entrance anchor (the main door's
  `FixtureEntrance` stands on it), the 4 m corridor `MediumRoomHallway1B(Clone)`,
  `SmallPillarRoom(Clone)` off its side (21.0 m from the main door to its fitted pose),
  `DoubleDoorRoom(Clone)` (16 m square, clear) at the corridor's end (32.4 m), and
  `SmallLRoom(Clone)` and `SmallStorageTile(Clone)` past a 0.5 m floor gap joined only by a
  walkable-area NavMesh link (premise: no floor under at least 0.4 m of the leg between the gap's
  two NavMesh edges). `Cube (1)` is added after the bake across the
  corridor near StartRoom and leaves 0.8 m beside it, so every walking path stays complete. By the
  main door's walk to each fitted pose only SmallLRoom and SmallStorageTile, past the gap with
  longer walks, rank ahead of DoubleDoorRoom (#1305 D18), and SmallPillarRoom, short of 25 m, ranks
  after every tile past it. With `Cube (1)` switched off the poses past the gap refuse the link and
  the cart spawns in DoubleDoorRoom, at least 25 m out, on the first proof after them (`RouteProved`,
  `RouteProofs` = its rank + 1), within 1 m of its clear-floor centre. A `[Payload] Level1Flow
  round 1` line prints the order, the centre offset and the gate mask.
- `PASS CartRoutes/AllRoutesRefused: tile='StartRoom(Clone)' source=entrance-room pose=(..) proved=1/<n> routes=[..]`:
  the same scene, baked afresh, with `Cube (1)` on and a crate in every room's own doorway approach,
  each leaving less than the chassis beside it. `Prove` to the main door refuses from all five
  candidates' centres (`routes=` lists the refusals). #1305 E1 (R13): the near-main last resort is
  chosen, the main-entrance room StartRoom (`entrance-room`) with `RouteProved`, and `Prove` from
  its placed pose passes.
- `PASS CartRoutes/NoFitAnywhere: tile='StartRoom(Clone)' source=entrance-room tier=.. pose(local)=(..) candidates=3 (closets, no fit)`
  and `PASS CartRoutes/NoFitEvenAtTheDoor: tile='StartRoom(Clone)' source=entrance-floor tier=.. pose(local)=(..) candidates=3 (closets, no fit) pillars=40`.
  Around (0, 0, 1500), one flat floor: `StartRoom(Clone)` (8 x 12 m) holding the main door, and
  three `Closet<N>(Clone)` strips of 1.9 x 13 m north of it, the only ranked candidates, which fit
  no tier. The cart stands in StartRoom, inside its bounds and within 0.15 m of its floor top, on
  a fitted rectangle. `NoFitEvenAtTheDoor` rebuilds the scene and adds 0.4 m pillars after the bake
  on every third grid cell of StartRoom in both axes, so no rectangle fits there either, and the
  cart stands on a measured floor point in it.
- `PASS CartRoutes/PastTheTileCap: tile='LoadingHallway(Clone)' scanned=26 (hallway last) rank=1/26 pose(local)=(..)`
  (#1305). Around (0, 0, 1200), one flat floor: `StartRoom(Clone)` with the main door,
  `LoadingHallway(Clone)` (8 x 8 m, a transit tile) beside it, given last of the tiles, and 25
  `Closet<NN>(Clone)` strips, 1.9 x 13 m each: rooms of 24.7 m2, 3 grid cells across, so no tier of
  the 4-cell-wide footprint fits. The scan runs in the collect's tile order, so the hallway is
  scanned 26th of 26 and holds the only fitted, `Walkable` pose (#1305 E1: a scan with no fit is
  never `Walkable`, so the order then ranks it first). Every candidate is scanned, so the cart
  spawns in the hallway, not in StartRoom, the main-entrance room.
- `PASS CartRoutes/MarchRound2Band: tile='DeepRoomA(Clone)' entrancePath=<d>m band=in proved=1/<n> walks AssemblyTile=<d>m DeepRoomA=<d>m DeepRoomB=<d>m order=..`
  (#1305 G6 (D18)). March round 2 of the #1305 playtest (Payload, log 13695-13698, t~654: the cart
  in `AssemblyTile(Clone)` at 26.7 m of main-door walk over rooms at 98.8 and 105.7 m). Around
  (-300, 0, 900), one flat floor: `StartRoom(Clone)` with the main door at its centre, a 4 m
  corridor that is no tile, and three 8 x 8 m rooms open onto it, `AssemblyTile(Clone)` (a room by
  its square bounds), `DeepRoomA(Clone)` and `DeepRoomB(Clone)`, whose fitted poses walk 26.7, 98.8
  and 105.7 m (premise: within 2 m of the log's). The order is DeepRoomA, DeepRoomB, then AssemblyTile
  (the 60-120 m band first, the walk nearest 90 m first); the cart spawns in DeepRoomA with
  `RouteProved`; and `SpawnBandName` of its walk, resolved inside the row, is `in`. On the base
  placer (nearest room at least 25 m first) the row fails at the order.
- `PASS CartRoutes/VowLibraryProofGate: tile='SmallRoom2(Clone)' source=clearance-scan proved=1/<n> order=..; lastResort tile='StartRoom(Clone)' source=<entrance-room|entrance-floor> proved=<0|1>/<n> refusal=..; Library route noCartRoute:link at (-12.5,-219.6,102.2) to (-12.5,-219.6,103.9)`
  (#1305 H2 (R22)). Vow (RubberRoomsFlow) of playtest-2026-10-05-1141 (LogOutput.log 3169-3182: all
  eight ranked poses refused `noCartRoute:link`, the first `Library(Clone)` at (-6.85,-219.57,94.65)
  with its break between (-12.5,-219.6,102.2) and (-12.5,-219.6,103.9);
  the placer held that pose and published `PAYLOAD_SPAWN source=clearance-scan:Library(Clone)
  entrancePath=86.6m band=in proved=0/8 route=noCartRoute:link`). The main door (-8.36, -219.46,
  65.89), Library's pose and its break are in world coordinates, floor tops at y -219.6, no walls;
  the rest is laid out freely: `StartRoom(Clone)` a 2.4 m square round the door, too small for any
  tier, so the main-entrance room holds no fitted rectangle while routes through it prove; floor
  that is no tile, a passage x -7.16..24, z 64..68 east, a corridor x 10..14 north off it and a
  hall x -16..14, z 103.65..109.65 west to the break; `SmallRoom2(Clone)` x 24..32, z 62..70 at
  the passage's end (about 36 m, band shallow); and, 0.5 m across a void south of that hall, an
  island hall x -80..-2.85 with `Library(Clone)` x -10.85..-2.85, z 91.25..99.25 and seven 8 m
  squares from x -38 west carrying the log's other names (`ConferenceRoom`, `MorgueTrans`, a second
  `Library`, `MainContLeft`, `RegularDoorwayHallway`, `RegularHallwayObjective`, `CornerBasement`;
  the log's six breaks collapse into the one). One walkable-area link joins exactly the log's
  corners. Premises: both corners sample onto the NavMesh with the void between them (no floor under
  at least 0.4 m of the leg); the eight island tiles rank first, Library first within 5 m of the log's
  86.6 m, SmallRoom2 ninth; `Prove` from the log's Library pose refuses `noCartRoute:link` at the
  log's corners (within 0.3 m); SmallRoom2's fitted pose (its placement alone) proves. (a) The gate:
  the cart spawns in SmallRoom2 (`clearance-scan`, `RouteProved`, `RouteProofs` >= 9), never
  Library. (b) The last resort: the same tiles without SmallRoom2 put the cart in StartRoom
  (`entrance-room` or `entrance-floor`), never on a `clearance-scan` pose. On the base placer (8
  proofs, then the held unproved pose) the row fails at (a) with Library, `RouteProved=False
  RouteProofs=8`.
- `PASS CartRoutes/TallTileProbeSnap` (`InteriorAnchorService`): around (60, 0, 300), a 16 m room
  walled 18 m high (bounds centre 8.75 m up) with a 4 m island, joined to nothing, 8 m above the
  floor under its centre; the entrance is outside, round a wall. The row first shows the pre-#1271
  probes (production `ResolveFloorPosition` for the centre, plus the old 5 m snap for the two
  retries) all land on the island with no complete path. `IsTileReachableFromEntrance` is true, and
  `EstimateTileEntrancePathDistance` is the complete path to the floor under the first retry,
  longer than the straight line. It needs the group's `StartOfRound`: the probe's raycast is
  skipped without one.
- `PASS CartRoutes/EntranceTileReachable` (`InteriorAnchorService`): around (120, 0, 300), a 40 m
  `StartRoom(Clone)` whose only floor is a 6 m corner patch with the anchor on it, so its three
  probe points have no NavMesh within 12 m. It is reachable with walk 0. Its twin 50 m east,
  without the anchor, is probed and unreachable, and `GetEntranceReachabilityTally` counts only the
  twin (1 evaluated, 0 reachable).

### NavMesh seams (#1305 J1 (R26))

The 2026-10-05 evening playtest's placer ran 94 route proofs: 2 passed and 63 refused
`noCartRoute:link` on ordinary floor, because the pre-R26 test demanded that a `NavMesh.Raycast`
between two consecutive corners end exactly on the other one, which a polygon border fails. Both
rows build their floor from several NavMesh surfaces, the way tiles meet (`SeamedNavMesh`): one
vanilla-agent bake per box, each over the scene's whole geometry and clipped by its box, with one
floor collider across each seam plane, so the floor runs on where two boxes meet. Each box's edge is
measured on the seam's doorway centre line with that bake alone loaded: a `NavMesh.Raycast` from
1.5 m inside the box towards 1.5 m past the plane stops where its mesh ends. The ray can also stop
inside the one bake (the 2026-10-06 head rerun's `Seam` ray stopped at x 298.667, 1.33 m short of
the plane, where a NavMesh tile border falls), so where that bake's mesh carries on 0.05 m past a
stop the ray resumes there (at most eight times). A high box whose edge stands more than 0.01 m off
its neighbour's is rebaked with that face moved by the difference (at most three times); the
premises print every pass's two edges, inner borders crossed and box faces. Unity does not join
separate `NavMeshData`, so a seam the walking path cannot cross gets one walkable-area
`NavMesh.AddLink` between points 0.004 m either side of it (the PASS lines print `links=`). Premises
per seam (`premise:` failures): the edges meet within 0.01 m; the floor is continuous across it
(physics); both ends sample onto walkable area; the `NavMesh.Raycast` from the low end stops at the
border short of the high end; and the seam joins for pathfinding.

- `PASS CartRoutes/Seam: proved across seam at (..) corners=<n>, seam=<w>m, leg=<l>m, links=<k>, rebaked=<r>`.
  Around (300, 0, 0), floor top y 0: one floor box x -44..8, z -4..4 (one collider) and a 0.4 m
  wall 3 m high across it on x = 0 with a 3 m doorway (z -1.5..1.5), wider than the cart; two bakes
  clipped at x = 0 meet in the doorway. Premises: the seam stands within 0.5 m of that plane; the
  walking path from the cart pose (x -40) to the door goal (x 4) is complete; two consecutive corners
  straddle the seam, both on walkable area, and the `NavMesh.Raycast` from the near one stops short
  of the far one. `Prove` from the pose, faced away from the goal, passes. The pre-R26 route refused
  `noCartRoute:link` there; the failure prints the production `Describe` line and the walking
  corners.
- `PASS CartRoutes/RendRound2: tile='..' source=.. proved=<0|1>/<n> order=..; ranked [BirthdayRoomTile(Clone)=.. LibraryTile(Clone)=..]; lastResort ManorStartRoomSmall(Clone)=..; seams=3 widths=[..] links=<k> rebaked=<r>`.
  Rend (Manor) of the same playtest: the placer ranked `BirthdayRoomTile(Clone)` (pose
  (14.77,-226.56,70.78), 95.2 m), `BathroomTileContainer` and `LibraryTile(Clone)` (pose
  (8.29,-219.54,86.07), 65.4 m); every ranked pose refused `noCartRoute:link` on floor, and the
  main-entrance room's last resort, `ManorStartRoomSmall(Clone)` at (2.52,-212.56,57.53) yaw 270,
  refused `noCartRoute:link at (9.9,-212.6,58.8) to (10.1,-212.6,59.1)` and spawned unproved
  (`route=unproved:lastResort`, `proved=0/53`). The scene keeps the three poses' x and z and
  flattens every floor onto the entrance storey (floor tops at y -212.56; the log's storeys at
  -219.54 and -226.56 and the ramps between them are not modelled), walls 3 m high:
  `ManorStartRoomSmall(Clone)` x -3..10, z 52..64, its east wall on x = 10 with a 3 m doorway
  (z 57.5..60.5) across the log's last-resort break; a vestibule that is no tile, x 10..22,
  z 52..66, with the main door (entrance 0, inside) at (18, -212.56, 59); `BirthdayRoomTile(Clone)`
  x 10..20, z 66..76 through a 3 m doorway (x 13.5..16.5) on z = 66; `LibraryTile(Clone)` x 0..14,
  z 76..92 through a 3 m doorway (x 10.5..13.5) on z = 76 into BirthdayRoomTile. Bathroom is left
  out and the walks are not the log's. Four bakes clipped at the walls' centre planes make each
  doorway a seam, and a floor collider that is no tile runs 2 m either side of each wall plane
  through its doorway, as `Seam`'s one floor does. Premises: the ranked candidates are
  BirthdayRoomTile and LibraryTile, both `Walkable`. The row proves both log poses (faced away from
  the door) and the last resort's (yaw 270) to the main door, then runs the placer. It fails if a
  ranked pose, the last resort or the placer's own route refusal is `noCartRoute:link`, printing
  each refusal; if the cart spawns on the unproved main-entrance last resort (`entrance-room` or
  `entrance-floor` without `RouteProved`) while a ranked pose proves; and unless a ranked pose took
  the cart (`clearance-scan` with `RouteProved`) or every ranked refusal is physical (`sweep`,
  `ledge`, `step`, `door` or `turn`; `path` is connectivity, not physics). The PASS line prints the
  last resort's own result. On the pre-R26 route every ranked pose and the last resort refuse
  `noCartRoute:link`.

### Slope legs (#1305 J1 (R26))

A NavMesh path climbs a walkable slope without a corner, since its string pulling is horizontal, so
the straight 3D line between two corners can run through the air over a ramp's foot or through a
hump under its crest. A link test that samples that line, with its 1 m reach, finds no mesh there
and refuses a walkable slope as `noCartRoute:link`; the probe must follow the mesh's height.

- `PASS CartRoutes/SlopeLeg: ramp proved corners=2 lineGap=<m>m; hump proved corners=2 lineGap=<m>m`.
  Around (400, 0, 0), one vanilla-agent bake of layer 8 boxes 4 m wide with no walls, every slope
  1.5 m over 6 m (14.0 degrees, inside the motor's step, wheel-normal and pitch rules), slope boxes
  2 m deep. Ramp, z -2..2: floor top y 0 over x -2..48, the ramp x 48..54, floor top y 1.5 over
  x 54..60; cart pose (0, 0, 0), goal (55.5, 1.5, 0). Hump, z 8..12: floor top y 0 over x -2..6, up
  to a 1.5 m crest at x 12, down to y 0 at x 18, floor top y 0 over x 18..26; cart pose (0, 0, 10),
  goal (24, 0, 10). The ramp's lower flat is 48 m, not 6 m: between 6 m flats the straight line
  strays at most 0.5 m from the floor, while 48 m of flat and a goal 1.5 m onto the upper floor put
  it about 1.30 m over the ramp's foot (the hump's is about 1.5 m under its crest). Premises per
  case: the walking path is complete with exactly 2 corners, and the straight line between them
  stands at least 1.2 m off the floor top somewhere (`LineGap`, physics rays down every 0.05 m).
  `Prove` from each pose, faced away from the goal, passes in both cases; the failure prints the
  production `Describe` line, the line's gap and the corners. A `LeavesMesh` that samples the
  corners' straight line refuses both `noCartRoute:link`; one whose probe carries the mesh height
  proves them.

### Jump-area links (#1262 P1)

The source is 2026-09-29 on Vow (Facility): 4 of 5 spawn candidates refused `noCartRoute:link`.
With `NavMesh.AllAreas` the shortest path took a vanilla tile's Jump link even where a link-free
detour existed. `PayloadCartRoute.Prove` now uses the caller's mask without
`PayloadCartRoute.JumpArea` (Unity's built-in Jump, 2). That takes 19 of `LargeForkTileB`'s 25
links out of the cart's path search. #1305 J1 (R26): a link on the walkable area is still caught by
what it is, a leg that leaves the NavMesh.

`RunLinkDetour` builds its own scene around (120, 0, 0). A start floor and a goal floor face each
other across a 3 m pit (x -1.5..1.5, z -2..10) with nothing under it. The pit's long sides from z 2
and its far end are walled with 3 m baked walls, so the detour turns round a wall corner, as in
`RunBentCorridor`, and not over a drop. The passage past the end wall (z 10.4..14, 3.6 m) is the
detour. One authored `NavMesh.AddLink` (bidirectional, `costModifier` -1) joins the two pit edges.
The row asserts `JumpArea` is 2 and is the project's `Jump`. Rows:

- `PASS CartRoutes/LinkDetour`: the link on area 2. The every-area walking path is complete and
  crosses the pit by the link, which is the scene's premise. `Prove(start, goal)` accepts. No
  corner, and no point of a leg sampled every 0.1 m, lies over the pit. The proven corner length is
  more than the pit crossing's and at least 12 m longer. The line prints both lengths, the span and
  the corners in scene-local coordinates.
- `PASS CartRoutes/LinkOnly`: a baked `DetourWall` closes the passage and the scene is rebaked, so
  the Jump link is the only way across. Walking on every area still crosses by the link, and the
  cart's mask has no complete path. `Prove` refuses exactly `noCartRoute:path`.
- `PASS CartRoutes/WalkableLink`: the same walled scene with the link on area 0. The cart's mask
  has a complete path over the link. `Prove` refuses exactly `noCartRoute:link`, because the leg
  over the pit leaves the mesh.

`RunPitLinks` keeps its filter: a flat `OffMeshLink` of at least 3 m whose ends sample onto the mesh,
whose every-area walking path is complete, which no NavMesh surface joins directly, and which spans
a real void: #1305 J1 (R26), by the fixture's own physics test, at least 0.4 m of the straight leg
with no layer 8 floor within 2 m under it (`FloorlessRun`; the PASS line prints `void=`). A link on
the Jump area must either refuse `noCartRoute:path` or be routed with corners that
never take it: no consecutive pair within 1 m of the link's two ends. The full proof may then refuse
the footprint, but never as `link`. A link on any other area must refuse `noCartRoute:link`. Each
row prints
`PASS CartRoutes/LargeForkTileB: <outcome>, link=<name>, area=<n>, span=...`, where the outcome is
`route round the pit, corners=<n>, length=<m>m, footprint=<accepted or refusal>`,
`route rejected reason=noCartRoute:path, footprint=...` or `rejected reason=noCartRoute:link`. At
least one pit link row is required.

## Squad radio call and response (#1271 S8, `VoiceChatterChecks.cs`)

`-Check Voice` (and `All`, after `RaidRetrievalChecks`) runs `BlacksiteVoiceChatterChecks.Run` and
prints `PASS voice chatter (#1271 S8)`, then runs `MeleeConnectChecks` for the baton-kill row, so the
focused group needs `-ContractsBundlePath` and `-EquipmentBundlePath`. The fixture builds the real
`BlacksiteSquadDirector` and voice director on six real members (Leader, Pointman, Rifleman, Rifleman,
Support, RearGuard) and drives the production senders. Boundaries: server identity, the voice
authority getter, the director lookup, one fake clip per event in `ContractAssetLoader`'s pool table
(restored afterwards), `PresentSquadVoiceServer` (recorded) and the diagnostics sink (captured, rate
limit bypassed). One editor frame has no clock, so the director's private clocks are released by
reflection between lines. Rows:

- Senders: each S8 wrapper and `ReportDeparture` requests its event once, with a fresh non-zero
  transition token (plain for `AnnounceBoarded` and `AnnouncePickup`), and the played line carries
  `IsCritical`'s verdict.
- Call and response: the Pointman's `MonsterContact` is answered by the Leader with
  `AcknowledgeContact, response=True`; a Leader call (`Pickup`) is answered by a non-Leader; a
  response moves neither `_nextOrdinaryAt` nor the noncritical cap, ignores both, and never queues
  another response. A queued response refuses a noncritical call (`channel busy with another queued
  request`) and yields to a critical one (`replaced queued request`); with nobody left to answer it
  logs `no eligible responder`.
- `Pickup` plays at once on the Leader under the ordinary lock and a full cap.
- A boarded member speaks his own `MemberBoarded`; an ambient `Patrol` with everyone aboard logs
  `no eligible speaker`.
- Fixture round: every new event once in mission order with its answer; each played line is echoed
  as `[VoiceFixture] [UAT][Voice] ...`. Calls still hit `ordinary cadence lock` back to back and
  `noncritical 20-second cap` past the cap.
- `MeleeConnectChecks` (2b): a baton blow that kills its crawler calls `ReportKillClearToSquad`
  exactly once, and a blow it survives calls it never.
- `BatonDropChecks.cs` (`BlacksiteBatonDropChecks`, #1702 S8; also under `-Check Voice` and `All`): Harmony counts
  `BlacksiteEquipmentAssets.DropServer` and `BlacksiteSoldierWeaponVisual.TrySpawnDeathDropServer`. A baton
  soldier's production `KillEnemy` must reach `DropServer` exactly once and a second `KillEnemy` must add nothing; a
  rifle soldier's death takes `TrySpawnDeathDropServer` and never `DropServer`. Red on base 316524c8 with
  `baton soldier death reached DropServer 0 times (expected 1)`.

Not covered: the clip pool contents, the manifest and ship call sites (the wrappers are driven
directly), the player baton-kill confirm, and what the lines sound like in game.

## Push grips (#1305 E5, `PayloadPushGripChecks.cs`)

`-Check PushGrip` runs one row, `PushGripReplay`, on the shipped `PayloadCart`, so it needs
`-ContractsBundlePath` and `-EquipmentBundlePath`. It replays playtest-2026-10-03-1702: the cart at
the :3056 `PAYLOAD_SPAWN` pose, moved until its production grip anchors sit within 0.02 m of the
:6208 grips. The pusher is a `FixturePlayer` with the vanilla `Player.prefab` rig rebuilt from an
embedded table of prefab numbers (transform locals, sibling order, both renderers' bone arrays; legs
stood up) and a Generic body Animator with no avatar, as live. It stands on `DriverHandlePosition`
facing the cart, and vanilla's arms glue runs before each first-person solve. Clauses: (a) body
`MaximumGripError` < 0.10 m; (b) each first-person hand within 0.05 m of its own side's grip at
camera pitch 0, 25 down and 15 up; (c) no position or scale change on any arm bone of either
skeleton (1e-5); (d) a second solve without the glue leaves the arms root still, and `Release`
restores the arm rotations (0.01 deg) and the root (1e-4 m). Run it as
`RunNative.ps1 -Check PushGrip -ProjectDirectory <scratch> -CompanyAssembly <Debug dll> -CoreAssembly <Debug core dll> -ShipBundlePath <..> -ContractsBundlePath <..> -EquipmentBundlePath <..>`;
it prints `PASS push grip replay (#1305 E5, PushGripReplay): ...` with every measured value.

Not covered: the live animator pose, the first-person look and sleeves, and remote observers.

## Push jitter (#1305 E6, `PayloadPushJitterChecks.cs`)

`-Check PushJitter` measures the third-person push frame by frame, so it needs
`-ContractsBundlePath` and `-EquipmentBundlePath`. The shipped `PayloadCart` sits on a flat collider
floor under the coupling harness (server authority, NetworkVariable writes, fresh balance config,
0.02 s fixed step); the pusher is the host's local `FixturePlayer` on the `PushGrip` vanilla rig,
whose root carries the `CharacterController`. The push starts through `OnAttachedClientChanged`
and `ToggleLocalView`. Each frame (`Time.captureDeltaTime = 1/fps`) awaits a real frame, runs the
fixed steps a 0.02 s accumulator says are due, puts the body bones back to the standing pose (the
write the live Animator makes before LateUpdate), runs the cart's `LateUpdate` and samples the
pusher root, the gameplay camera and the body's `spine.004`. Neutralised with
prefixes: `UpdateLocalCartInput` (input asset and RPC; the row writes the drive fields itself),
`WasInteractPressedThisFrame` and `PayloadPushPatches.EnsureApplied`. Scenarios A (forward) and B
(forward and steer) at 77 and 144 fps; the window is 2 s after at least 0.5 s and the cart at
its drive speed. It prints one `[PushJitter] scenario=... headReversalCm=...` line per scenario,
writes a CSV per scenario to `-PushJitterDirectory` (default `<own artifacts>\push-jitter`), and fails when the pusher, camera or head
reverses by 1 cm or more between consecutive frames. The base's start/stop lean impulse
(`_pushLeanImpulse`, `_lastPushInstantSpeed`), deleted by the fix, is sampled only when the DLL
still has it, so the row runs unchanged on both; without it the lean CSV columns are empty and
`leanFlips`/`leanMaxSwingDeg` print `n/a`.

Not covered: the animated walk cycle (the fixture holds one static pose), vanilla's own
`PlayerControllerB.Update` (gravity `Move`, look input), mouse orbit and remote observers.

## Group elevator ride (#1305 G3, `ElevatorGroupChecks.cs`)

`-Check Elevator` runs `RunGroupRows` last, after `RunFlood`, in a scene of its own: the boarding
rows' cabin (2.5 m square, door on +x, 37 m shaft, both lobbies baked) with the link rows' fixture
mission, broker and ledger, and members driven through the production coordinator
(`TryHandleDestination`, then `TickActiveInteraction` and `TickMaintenance` each real frame at a fixed
30 or 60 fps). The ledger judges each member while his link runs. The car answers commands as
vanilla's `MineshaftElevatorController` does: `CallElevatorOnServer` for the other floor sets
`elevatorCalled` and adds 0.09 s to `callCooldown` (clamped to 4 s); each server frame a standing
called car counts it down and switches direction at zero; `PressElevatorButtonOnServer` switches a
standing car. A switched car shuts, travels at 8.3 m/s, finishes on arrival and opens 2.4 s later
(the live finished-to-open gap). A frozen car takes a call and never switches. Every call and switch
is counted and ordered against the `[UAT]` lines, which each row echoes for the replay skills. All
five rows run; their failures throw together. Rows:

- `PASS #1305 G3 R3 1571-1621 group ride`: the 2026-10-04 R3 shape. Four members at the top
  staging, one goal 6.7 m out from the bottom landing, the car parked open at the top, 62 s
  simulated at most. Each member logs one `event=boarded` before the car's only direction switch
  and one `event=arrived` after it, every link is `Complete`, and there is no
  `released ... reason=stalled` and no `[UAT][Monitor] stalled`. The message names the boarded,
  arrived, switch, stalled and complete counts.
- `PASS #1305 G3 far-floor call answered`: the car parked open at the bottom, one member at the top
  with a bottom goal. One `CallElevatorOnServer` while the car stands at the bottom, the switch
  within 4 s of `event=reserved` (vanilla's cooldown cap), boarded then arrived, `Complete`, no
  stall. It prints the cycle: call to switch, switch to finished, finished to doors open, doors to
  boarded, boarded to arrived.
- `PASS #1305 G3 far-floor call not answered`: the same car, frozen. The trip ends
  `released ... reason=refused, cause=callNotAnswered` once, at least 4 s and under 8 s after
  `reserved`, with one call in that car state and no `[UAT][Monitor] stalled`.
- `PASS #1305 G3 follower rides with his lead`: lead and follower at the top staging, the car parked
  open at the top, the lead's link under way. The follower's `Motion.FollowGoalFor(lead, 1)` lies
  within 1 m of the bottom landing (`TryGetNativeLandings`) and outside the car's column. Issued
  through `TryHandleDestination`, it becomes his own `Elevator` task; both `event=boarded` precede the
  one switch, both arrive, both links are `Complete`, and no line says `cause=cabinGoal`.
- `PASS #1305 G3 far caller waits for boarding`: the group ride's four members and goal, plus member
  4 at the bottom staging with a top-lobby goal, all five goals issued on one frame, 62 s at most.
  All four top members log `event=boarded` before the car's first direction switch, which comes at or
  after the last of those lines. The switch may be either kind: the riders' inside press, or member
  4's call, since he holds the command lease and the riders need none. The `PASS` line names which.
  Member 4's `CallElevatorOnServer` (every bottom call is his), if any, comes at or after the last
  top boarded line. All four arrive at the bottom; member 4 then boards there, rides up and arrives
  at the top. All five links are `Complete`, with no `reason=stalled`, `[UAT][Monitor] stalled` or
  `reason=refused`.

On the base (`ab10ecc5`) the first four rows are red. The group ride carries one rider, and each of
the others is released `reason=stalled`. In both far-floor rows the holder calls every tick and is
released `reason=stalled` at the 8 s window. In the follower row the follow goal lies on the lead's
own floor. The far-caller row needs the head's group boarding, so its red proof is a mutant that
removes the far-boarding guard, not the base. Run it as
`RunNative.ps1 -Check Elevator -ProjectDirectory <scratch> -CompanyAssembly <Debug dll> -CoreAssembly <Debug core dll> -ShipBundlePath <..>`;
it prints the five `PASS` lines above and then `PASS focused Elevator`.

Not covered: the vanilla animator's own travel and door timing (the fixture moves the cabin at a
fixed speed and opens 2.4 s after arrival), the 14 s finish timer, client replication of the car and
the carried bodies, squad planner orders (the goals and the follow goal are issued directly), and a
pushed cart in a group cycle.

## Seraphim eye and beam (#1336 S6, `SeraphimEyeBeamChecks.cs`, `-Check SeraphimEye`)

`-Check SeraphimEye` loads the authored sidecar named by `-SeraphimBundlePath` (default
`runtime-assets/y4ngz-seraphim.bundle`; its `seraphim.prefab` Animator already carries
`seraphim.controller`) and drives the candidate's `SeraphimEnemyAI` by reflection. Every row is
synchronous inside one play-mode frame; the AI is added to an inactive body and stays disabled, so
none of its Unity messages run, and the animator is stepped by hand (`Play` + `Update(0)` for a
sampled frame, `Update(1/60)` for N4). Rows, in order:

- N1 (runs on base too; base members only): on the pre-warmed body (scale 12, `EnsureCompositeVisual`
  while inactive, then once active), at awakening 0.3/0.5/0.7 and idle 0/0.5, `UpdateBeamVisual`
  with a cultist target id 0 must write line position 0 at the `Main_eye` bone within 1e-3 m. A
  guard fails the row if the eye lies within 0.1 m of the legacy `root + up * clamp(scale*0.28, 2, 6)`
  point or the awakening samples do not animate `Ophanim/Root`.
- N2: `_eyeBone` is the `Main_eye` Transform after `EnsureCompositeVisual` on the inactive body.
- N3: at the prefab rest pose the eye's gaze (`MainEyeLocalGazeAxis`) in root space is within 5 deg
  of `Euler(0, SidecarFacingYawDegrees, 0) * forward`, so a rebuilt bundle with a turned eye fails.
- N4: idle state at weight 1, the root flying at (6, 2, 0) m/s for 1.5 s, then still for 2 s;
  `UpdateEyeAim(1/60)` each step. Per step the gaze turns at most `MaxTurnDegreesPerSecond / 60 + 0.05`
  deg and the eye bone does not move (1e-4 m); after the travel the gaze is within 2 deg of the
  velocity, after the rest within 2 deg of the flattened facing.
- N5 (informational): per clip state, the largest angle between the authored gaze and the facing
  over 10 samples.

Not covered: networked peers, the aim target replication, LateUpdate ordering in a live frame and
the rendered look of the eye and beam.

## Scan node policy (#1702 S18, `ScanNodePolicyChecks.cs`, `-Check ScanNodes`)

`-Check ScanNodes` builds or reconfigures every Contracted and LethalCCTV scan node through its production
producer, found by reflection in the candidate DLLs, and checks it against the scan policy table with
literal numbers (Pickup 13/1, Fixture 20/1, SmallFixture 8/0, Enemy 32/1, GiantEnemy 64/1): maxRange,
minRange, line of sight required, nodeType, creatureScanID -1, the node's layer (`ScanNode`, 22 when
undefined) and an enabled trigger Box or Sphere collider. It needs `-CctvAssembly` with the candidate
`LethalCCTV.dll`; without it RunNative refuses the group, and the loader resolves the candidate's fixture
copy ahead of every profile DLL, so a deployed Gale copy never stands in. Its rows load no bundle, but
RunNative requires the ship bundle for every group: `runtime-assets/blacksite-ship.bundle` by default
(gitignored, so hard-link or copy it into the worktree), or `-ShipBundlePath <path>`.

Creation rows call the producer on a stand-in parent under one inactive holder; reconfiguration rows
(Bundy's authored child, the drill's `UpdateScanNode`, the Seraphim and cultist runtime configure) pre-seed
the node. Every `ScanNodeProperties` the fixture attaches starts at sentinels (maxRange 99, minRange 99, no
line of sight, nodeType 7, creatureScanID 5, layer 0), so a field the producer does not write fails.
What the fixture owns: the `GameObject.AddComponent(Type)` redirect to attachable subclasses for imported
game components (`FixtureScanNode`, `WasteFixturePhysicsProp`, `ScanFixtureShovel`, `FixtureCollision`),
the DawnLib registration skips, and stand-in visuals in place of the slag ingot and stun baton bundles.
The baton and ingot rows clear `DroppedBaton` and the ingot registration first, so the producer really
builds the node; every static they write (`DroppedBaton`, the equipment `Assets`/`Missing` caches,
`_attempted`, `_bundle`, the ingot registry and asset statics, the logs) is snapshotted before the
group and restored after it, and only objects built during the group are destroyed. The Seraphim and
cultist (White, Red, Black) prefab rows run the real preparers on stand-in prefabs; a preparer that
throws fails its row. The two Stranger rows (#1863) build a prefab like the shipped bundle (a layer 19 root
with a kinematic Rigidbody and a solid capsule, a `ScanNode` child with or without a trigger box), run
`BundyPlugin.EnsureScanNode` with the `StrangerScanHeader`/`StrangerScanSubText` constants read by
reflection, require the header "The Stranger", no sub line and the node's own kinematic Rigidbody, and
replay vanilla `HUDManager.AssignNewNodes`' sphere cast on the live stand-in, which must resolve the hit to
the node's `ScanNodeProperties` (not the root). The Security Drone row (`SecurityDroneAssets.AddDroneScanNode`,
root Rigidbody, vanilla scan resolution) runs LethalCCTV's private `SecurityDroneAssets.AddDroneScanNode` on
a layer 19 root that carries a kinematic Rigidbody, like the drone prefab, requires max 15 / min 1, nodeType
Danger, the header "Security Drone", line of sight, creatureScanID -1, layer 22 and an enabled trigger box,
and replays the same sphere cast through the shared `RequireVanillaScanResolution` helper (the Stranger
rows' helper), so the hit must resolve to the node's own `ScanNodeProperties`. The Drone Core row
(`SecurityDroneAssets.AddDroneCoreScanNode`, root Rigidbody, vanilla scan resolution) does the same on a layer 6
root with a kinematic Rigidbody: max 13 / min 1, nodeType Scrap, the header "Drone Core", line of sight,
creatureScanID -1, layer 22, an enabled trigger box and the resolved hit on the node's own `ScanNodeProperties`.
Each row prints
`SCANROW <row> max=<n> min=<n> los=<b> type=<n> creature=<n> layer=<n> trigger=<b> PASS|FAIL` (the hard
drive row adds `scrap=<n>`, which must be 200); any FAIL fails the group, which ends with
`PASS ScanNodes (#1702 S18): <n> rows ...` in the log and `PASS focused ScanNodes (<n> rows)` in
results.txt:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/BlacksiteLandingCombatChecks/RunNative.ps1 -Check ScanNodes `
  -CompanyAssembly src/Y4NGZCompany/bin/Debug/Y4NGZCompany.dll -CoreAssembly src/Y4NGZCore/bin/Debug/Y4NGZCore.dll `
  -CctvAssembly src/LethalCCTV/bin/Debug/LethalCCTV.dll -ShipBundlePath runtime-assets/blacksite-ship.bundle
```

Not covered: the vanilla HUD scan itself (range, line-of-sight raycast, the pin's through-wall reveal),
networked peers and the shipped bundle prefabs.

## Mainframe screen clone (#2145 S4, `MainframeCloneChecks.cs`, `-Check MainframeClone`)

`-Check MainframeClone` constructs LethalCCTV's real `MainframeTerminalPages` (by reflection, with null mainframe, audio and callbacks) on a
fake ship terminal shaped like vanilla: a `FixtureTerminal` (a `Terminal` subclass, like the other imported game components here) whose inactive
`terminalUIScreen` canvas holds `MainContainer/Scroll View/Viewport/InputField (TMP)/Text Area/Text`, `Scroll View/Scrollbar Vertical` and a
`CurrentCreditsNum` branch. Every object a row creates is destroyed in the same frame, so the Terminal's `Start` never runs. It needs `-CctvAssembly`
with the candidate `LethalCCTV.dll` (RunNative refuses the group without it); it loads no bundle, but RunNative requires the ship bundle for every
group. Focused only, never in All. The effective alpha is the product of the enabled `CanvasGroup`s from the clone's text up to the clone's root.
Each row prints `PASS <row>` or `FAIL <row>: <message>`; any FAIL fails the group.

- `TransparentTextGroupShows`: `CanvasGroup`s of alpha 0 on the source field and `Text`, and one of alpha 0 that is not interactable on the `Viewport`. The
  clone is a clone, its text's effective alpha is 1, every group on the text's way is interactable, the cloned field's `IsInteractable()` holds, and the
  ship terminal's own groups are unchanged.
- `TwoLandingsBothShow`: a landing built while the source group is opaque, its copy destroyed, the group set to alpha 0, a second landing built; both copies show.
- `ShipSessionMarginCleared`: a source `Text` margin of (0, 40, 0, 0) leaves the clone's margin at zero.
- `UnusableCloneFallsBackToStandIn`: a source field with no text viewport builds the stand-in (not a clone) with a screen and a text, effective alpha 1.
- `NoForeignGroupLeavesCloneWithoutGroups`: a source with no `CanvasGroup` gives a clone with none; a source whose only group is the scrollbar's, at alpha 0.25,
  gives a clone whose only group is the scrollbar's, still at 0.25.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/BlacksiteLandingCombatChecks/RunNative.ps1 -Check MainframeClone `
  -CompanyAssembly src/Y4NGZCompany/bin/Debug/Y4NGZCompany.dll -CoreAssembly src/Y4NGZCore/bin/Debug/Y4NGZCore.dll `
  -CctvAssembly src/LethalCCTV/bin/Debug/LethalCCTV.dll -ShipBundlePath runtime-assets/blacksite-ship.bundle
```

Not covered: a rendered frame of the mainframe glass, the real ClickableTerminal, networked peers and the clone's text font (the fixture's
text has no font asset).

## Turret console prefab clone (#2145 S1, `TurretConsolePrefabChecks.cs`, `-Check TurretConsole`)

`-Check TurretConsole` runs the real private `TurretConsoleFurnitureRegistry.EnsurePrefabBuilt` (by reflection, so the row compiles against any
`Y4NGZShipSystems.dll`) and instantiates the template it caches exactly as NGO's client spawn path does: `Object.Instantiate(template)`, no parent and
no `SetActive` (`NetworkSpawnManager.InstantiateNetworkPrefab`). A copy that stays inactive never runs its `NetworkBehaviour`s' network spawn
(`NetworkObject.InvokeBehaviourNetworkSpawn` skips a behaviour that is not `isActiveAndEnabled`) and never runs `TurretConsole.OnEnable`, which is how the
console was missing for every non-host player. The row throws its own message for each of:

- the clone's root is not `activeInHierarchy`;
- an exception was logged while the clone enabled;
- a `NetworkBehaviour` of the clone (`AutoParentToShip`, the `InteractTrigger`) is not `isActiveAndEnabled`, or the clone has no `InteractTrigger` or `AutoParentToShip`;
- the template ran `OnEnable` (a non-skipping Harmony prefix counts calls per instance), or the clone did not run it exactly once;
- the clone root's `hideFlags` are not `None`, or the template's are not `HideAndDontSave`;
- the console's resolved `VisualRoot`, `OperatorAnchor`, `OperatorStand`, `Trigger`, `Placeable` or `Parent` is missing, outside the clone or inside the template.
- the template is not under its inactive `<PrefabName>Holder`, or its `NetworkObject.AutoObjectParentSync` is not true after the build (the build also fails the row when it logs an
  exception, as NGO's `NotListeningException` does when the holder reparent meets no listening `NetworkManager`, which is what the production call at plugin load meets).

The fixture is an inactive `FixtureRound` as `StartOfRound.Instance` with an `elevatorTransform` (vanilla `AutoParentToShip.Awake` dereferences it) and an
unlockables list of one entry; the registry's unlockable id is set to that entry, so `ConfigureSpawned` skips the external furniture registration. The
`GameObject.AddComponent(Type)` redirect hands the template attachable subclasses of `AutoParentToShip`, `PlaceableShipObject` and `InteractTrigger`
(`FixtureAutoParent`, `FixturePlaceable`, `FixtureInteractTrigger`). The sidecar bundle is not staged, so the builder takes its generated housing and
anchors; the `InteractTrigger`, the placeable handle and `OperatorAnchor` are generated either way. Every static the row touches (the registry, the console
list, the registered stands, the sidecar bundle map, `StartOfRound.Instance`) is put back after it. The candidate DLL is `-ShipSystemsAssembly` (default
`src/Y4NGZShipSystems/bin/Debug/Y4NGZShipSystems.dll`), copied to the fixture and loaded by path ahead of every profile DLL. It loads no bundle, but
RunNative requires the ship bundle for every group. Focused only, never in All. The group runs two rows and ends with `PASS turret console template clone is live (TurretConsole)`
and `PASS turret console late-join copy wakes with its own unlockable id (TurretConsole)` in the log and `PASS focused TurretConsole (2 rows)` in results.txt:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/BlacksiteLandingCombatChecks/RunNative.ps1 -Check TurretConsole `
  -CompanyAssembly src/Y4NGZCompany/bin/Debug/Y4NGZCompany.dll -CoreAssembly src/Y4NGZCore/bin/Debug/Y4NGZCore.dll `
  -ShipBundlePath runtime-assets/blacksite-ship.bundle
```

Not covered by the first row: the live NGO spawn (a `NetworkManager`, the `AutoParentToShip` offsets across peers) and the authored console visual and its screen.

### Late joiner's copy (`RunLateJoinStamp`)

DawnLib's `Terminal.Awake` hook adds the hidden furniture entries and stamps each template's `AutoParentToShip.unlockableID` and `PlaceableShipObject.unlockableID`
with the list count after the `Add`, one past the entry's own index. Netcode then copies the template, and vanilla `AutoParentToShip.Awake` reads that id inside
`Instantiate`. The second row emulates the scene load with the plugin's own hooks and asserts the copy wakes with the console's own list index:

- Hooks are discovered by reflection, with no method name assumed: every static `[HarmonyPostfix]` in the ShipSystems assembly whose `[HarmonyPatch]` (on the method or its
  class) targets `StartOfRound.Awake` or `Terminal.Awake`. Each is invoked with the fixture `StartOfRound` for a `StartOfRound` parameter and `null` for anything else, and the
  list count must be unchanged after every one (nothing appended, nothing twice). The row fails when no `StartOfRound.Awake` postfix is found.
- Four sequences, each run in two sessions that keep the registry's statics (a new fixture list with a different console index per session, the same stale stamp
  emulated again): the console entry last in the list, and another mod's entry after it (index + 1 is then valid but wrong), each with Terminal hooks first while
  `StartOfRound.Instance` is null and then the `StartOfRound` hooks, and with the `StartOfRound` hooks first while the entries are not yet in the list and then the entry insert,
  the stale stamp and the Terminal hooks.
- The copy is `Object.Instantiate(template)`; a Harmony prefix on `AutoParentToShip.Awake` records the id of the copy named `<PrefabName>(Clone)` and skips the vanilla
  body. Red message: `TurretConsole copy woke with unlockableID <n>, want <index>: the template still carries DawnLib's stale stamp (<count after insert>) when Netcode makes the copy (<sequence>).`
- After the console assertion of every sequence the fuel chute and the exterior battery must be untouched: the emulated DawnLib hook inserts their items (named as their registries
  name them) ahead of the console's and stamps their templates the same way, and after both Awake hooks the template's `AutoParentToShip` and every `PlaceableShipObject`
  (inactive children included) must still carry that stale stamp. The early stamp covers the console only; stamping the chute early makes
  `FuelChuteFurnitureRegistry.TryFindSpawnedReplica` match on a client and wakes the chute copy on every joiner. Red message: `TurretConsole hooks changed the <chute|battery> template id from <stale> to <n>: the early Awake stamp must cover the console only (<sequence>).`
- Preset by the row: the registry's `_dawnUnlockableDefined` is true (DawnLib is not driven), its template and `_unlockable` item are built before any ship exists
  (`EnsurePrefabBuilt`, `EnsureUnlockableDefined`, as at plugin load) and that item is what the emulated DawnLib inserts; `ShipFurnitureUnlockable.EnsureAllRegistered` is
  skipped (a candidate whose copy's `OnEnable` calls it when the id is unset would build the other furniture). The chute and battery registries are set the same way except
  that their `_prefab` is a fixture template (an `AutoParentToShip` root and an inactive `PlaceableShipObject` child on `FixtureAutoParent` and `FixturePlaceable`) rather than
  their built prefab, so their `EnsureRegistered` would restamp it with the entry's real index; their `_unlockable` comes from their own `EnsureUnlockableDefined`. Statics, `StartOfRound.Instance`, the template, its holder,
  the copy and the patches are restored or destroyed after the row, with the first row's ownership rules (the chute and battery registry statics are snapshotted and put back, their fixture templates destroyed).

Not covered: the real chute and battery builds, the real DawnLib insert and a `NetworkManager`.

## A hidden hull takes its cargo off the screens (#1702 S19, `ReactiveChecks.RunHullHiddenCargo`, `-Check HullCargo`)

While a hover ship waits Offsite its hull is hidden (#1702 S8), but the CCTV `BLACKSITE CRATE` marker
and the radar icons of the loot it carries stayed at the Offsite point, about 185 m out. `-Check HullCargo`
runs two rows on a mission, hull and crates of its own and prints one `PASS` line per row, then
`PASS focused HullCargo` in results.txt. The All path does not run it.

- `CRATE_MARKER_FOLLOWS_HULL`: the hull's retrieval crate standing on its deck has no `BLACKSITE CRATE`
  marker on `MoonContractObjectiveMarkerApi.GetActiveMarkers` (what LethalCCTV draws) while the hull is
  Offsite. The same crate parked on the moon while the hull is away has its marker, the recall
  (`Returning`) draws it again, and a second retrieval crate the hull does not carry keeps its marker
  throughout. It fails if `MoonContractState`'s crate loop reads the owner's raw
  `SuppressVisualRenderers`, which the hull ride never sets, instead of `VisualRenderersSuppressed`.
- `RADAR_ICON_FOLLOWS_HULL`: `LateUpdateReplica` deactivates the vanilla radar icon of a Loaded rack item,
  and of a closed crate's cargo, while they ride the hidden hull. It activates exactly those icons again on
  the recall, when a record leaves Loaded and on the mission's own `OnNetworkDespawn`. A closed crate on the
  moon hides its cargo's meshes but keeps its icon. A Staged record, an item the manifest does not hold and
  an icon that was already inactive are never touched, and three unchanged frames hold the same state. It
  fails without the `ApplyRadarIcon` call in `LateUpdateReplica`. LethalCCTV's loose-scrap dots
  (`RadarOverlay.DrawLooseScrap`, `VanillaRadarFeed.UpdateItemMarkers`) skip an item whose icon is inactive,
  so they follow the icon; this group does not load LethalCCTV.

Nothing is spawned and no frame passes. The fixture writes the hull phase, the crate's cable phase and
its retrieval flag to their NetworkVariable backing fields, and the records to the list's NativeList.
`Resolve` answers from the fixture map. The crate's hull, which `RidesHiddenHull` finds through the
spawned active mission, is written to the field where the crate caches it, and `RefreshHullRide` is
called the way the crate's `Update` calls it. Each radar icon is a plain GameObject standing in for the
one vanilla `GrabbableObject.Start` instantiates from `itemRadarIconPrefab`. The ship bundle is required,
as for every group:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/BlacksiteLandingCombatChecks/RunNative.ps1 -Check HullCargo `
  -CompanyAssembly src/Y4NGZCompany/bin/Debug/Y4NGZCompany.dll -CoreAssembly src/Y4NGZCore/bin/Debug/Y4NGZCore.dll `
  -ShipBundlePath runtime-assets/blacksite-ship.bundle
```

Not covered: the vanilla radar camera and the CCTV radar drawing the icons, a `Departing` hull past its
hide instant on a server clock, networked peers (every input is replicated, and each peer evaluates the
same rule locally) and a late joiner, whose first replica pass runs this same rule.

## An unfilled performance report (`UnfilledReportChecks`, `-Check ReportUnfilled`)

`-Check ReportUnfilled` (and the All path) runs Contracted's real `MoonContractRoundEndState` on a hand-built
pending outcome and reads every Warning and Info from the `ManualLogSource` it logs through, with the Core `LogGate`
round keys re-armed before each row except where a row names its own order. It prints one `PASS ReportUnfilled <row>`
line per row, then `PASS focused ReportUnfilled` in results.txt. The rows need no contract asset and no frame; like every
group, the run still needs the ship bundle. Every static a row changes (pending outcome, report retry fields, unsent round-end
payload and its retry clock, side-objective snapshot, staged report, `StartOfRound` singleton, Core round event subscribers,
Contracted's log source) is restored when the group ends; no row publishes a report or opens the report window, so the
report-UI statics stay as they were.

- `ContractOutcomeLeftPendingIsClearedWhenNoReportRetryRuns`, `ClearedContractOutcomeWarnsOnceNamingTheMissingReportRequest`,
  `RoundStartDiscardsNothingAfterTheOutcomeWasCleared`: `SettleReportLeftPending` on a contract outcome with no report retry
  clears it, logs the one Warning naming the missing report request, and leaves round start nothing to discard.
- `SecondSettleOfOneOutcomeLogsNoSecondWarning`: a no-contract outcome whose quota changed is settled (one Warning, cleared),
  put back pending with no new capture and settled again: no second Warning, and it is cleared again.
- `WarningOfOneRoundNeverSpendsTheNextRoundsGateKey`: Core's real `ShipReadyToLand` round event (with the `LogGate.ClearRound`
  subscriber `CorePlugin` registers, removed again afterwards) re-arms the gate before Contracted's backstop settles round N's
  outcome with one Warning; round N+1's report retry then gives up with no gate clear in between and logs its own Warning
  naming the new contract.
- `MoonWithoutDayClockLogsOneInfoAndNoWarningAndNoSecondInfoInTheRound`: a `StartOfRound` whose level has `planetHasTime` false
  settles a left-pending contract outcome with one Info (`this moon shows no end-of-round report`) and no Warning, clears the
  outcome, and the backstop running again on the same outcome (put back pending with no new capture) logs no second Info.
- `UnchangedQuotaWithoutContractIsLeftPendingAndSilent`: `SettleReportLeftPending` leaves a no-contract outcome alone and logs nothing.
- `UnchangedQuotaWithoutContractReachesTheQuotaRuleAndStaysSilent`: `SettleUnfilledReport` on a no-contract outcome whose quota
  did not change logs nothing and clears the outcome.
- `ChangedQuotaWithoutContractWarnsOnceAcrossTheRoundAndTheNextRoundStart`: `SettleUnfilledReport` on a no-contract outcome whose
  quota changed logs the one Warning and clears the outcome; `DiscardStaleRoundEndState` at the next round start logs no
  second Warning.
- `RetryGivingUpOnAClosedScreenWarnsOnceAndClearsTheOutcome`: the real report retry driven by hand on a null HUD ends with
  one Warning (`the end-of-round screen closed before the report was filled in`) naming the contract, and no pending outcome.
- `NoContractClientOutcomeIsNotPendingAfterTheRetryGivesUpOrTheHostReportArrives` (`UnfilledNoContractChecks`): a client's
  no-contract outcome, still awaiting the host's verdict, whose retry gives up on a null HUD leaves
  `IsPerformanceReportPendingOrApplying` and `_hasPending` false; a yielding host's round-end report delivered afterwards
  through `ApplyServerRoundEndReport` is stored and leaves both false. The host-report statics it sets are restored.
- `S6n1` (`RunS6n1`, the Report Speed clip-clock regression row; needs no round state and runs first): a one-state in-memory
  `AnimatorController` over a 2 s clip is stepped by hand for 1 s at `Animator.speed` 1, 0.8, 0.5 and 0. It prints
  `PASS ReportUnfilled S6n1: L=2.0000 | speed=1.0: length=..., nt=..., nt*length=..., nt*clipLength=..., state.speed=...,
  speedMultiplier=..., speedChangeNoUpdate length=... | speed=0.8: ... | speed=0.5: ... | speed=0.0: ...` (4 decimals,
  `Infinity`/`NaN` as Unity returns them). It asserts the state name, that `normalizedTime` is `speed` times its speed-1 value
  (so 0 at speed 0) and, at 1, 0.8 and 0.5, that `length` is the clip's length over the speed and `normalizedTime * length`
  the 1 s of real time stepped (1e-3 each). At speed 0 only its `length` and `normalizedTime * length` are printed, not
  asserted. `speedChangeNoUpdate` is printed only too: the length read right after the speed-1 second once `Animator.speed`
  is set to 0.8, with no `Update` in between.
- `S6n2` (`RunS6n2`, runs right after `S6n1` on a fresh probe built the same way): the report clock's reading
  `ContractPerformanceReportUi.TryStockClipSeconds`, reached by reflection, is read after `Play` and `Update(0)` and after each
  of four `Update(0.25)` steps. At speeds 1 and 0.8 each step must add `0.25 * speed` clip seconds and the second must end at
  `speed` (1e-3 each), at 1 every reading must equal `normalizedTime * length` bit for bit, and at 0 it must return false. It
  prints `PASS ReportUnfilled S6n2: speed=1.0: clip after 1.0 s=..., per 0.25 s=.../.../.../... | speed=0.8: ... | speed=0:
  readable=False`.

## A second lobby (`SecondLobbyChecks`, `-Check SecondLobby`)

`-Check SecondLobby` (a focused group, not in All) runs Contracted's real named-message registration of four classes against a
first and then a second `CustomMessagingManager` on one `NetworkManager`. That is what a second lobby in one game process gets:
NGO keeps `NetworkManager.Singleton` and builds a new messaging manager on every host or join. Each row adds a `NetworkManager`
to an inactive GameObject, so its `Awake`, `OnEnable` and `OnDestroy` never run (no prefab set-up, scene-unload hook,
`Application.runInBackground` write, `DontDestroyOnLoad` or singleton claim). NGO's own non-public setters and constructor then
make it listening and the singleton and give it each messaging manager; it is neither a server nor a connected client, so no
row sends a message. After each call the row reads the names and handlers from that messaging manager's own tables. It prints
`PASS SecondLobby <row>: ...` per row and `PASS focused SecondLobby` in results.txt. A failed row logs
`FAIL SecondLobby <row>: ...` naming each message the manager lacks, the next row still runs, and the group then throws one
exception carrying every failed row's text. The rows reach every Contracted member by name only. The group needs no contract
asset and no frame; like every group, the run still needs the ship bundle. When a row ends, `NetworkManager.Singleton` is back,
the row's `NetworkManager` is destroyed, and every static of the classes it called is restored: each static field's value, the
entries of an array, list, set or dictionary such a field holds, and the fields of a Contracted or Core object it holds (the
registration latches, the late-join resync, the summary and verdict tables). The row logs how many static fields it restored.
`BlacksiteStateIgnoresAShortMessage` is the exception: it adds no `NetworkManager`, reads no messaging tables and logs no
static-field count; it hands `MoonEscalationState`'s receive handlers host payloads directly, and its failure names the state
values that changed.

- `QuotaHandlersFollowTheMessagingManager`: `QuotaSyncNetwork.EnsureNetworkHandlers` registers `Y4NGZCompany.QuotaRoundEnd.v1`
  and `Y4NGZCompany.QuotaValue.v1` on each manager.
- `ProgressionHandlersFollowTheMessagingManager`: `ContractProgressionNetwork.EnsureNetworkHandlers` registers
  `Y4NGZCompany.ContractProgression.v1` and `Y4NGZCompany.ContractProgression.Replay.v1` on each manager (statics of
  `ContractProgressionEvents` too, whose round id the replay reset reads).
- `AssignmentAndQuotaHandlersFollowTheMessagingManager`: `MoonContractState.TryRegisterAssignmentSnapshotHandler` registers
  `Y4NGZCompany.ContractAssignments.v3`, `Y4NGZCompany.BlackoutZones.v1`, `Y4NGZCompany.BlackoutSurge.v1` and, through Quota,
  the two quota names on each manager.
- `BlacksiteHandlersFollowTheMessagingManager`: `MoonEscalationState.EnsureNetworkHandlers` registers
  `lgu.contracts.escalation.blacksite.state`, `lgu.contracts.escalation.blacksite.crate.request` and
  `lgu.contracts.escalation.blacksite.crate.opened` on each manager. A latch on the `NetworkManager` fails it on the second
  manager.
- `BlacksiteStateIgnoresAShortMessage` adds no `NetworkManager`: it calls `MoonEscalationState.OnReceiveState` and
  `OnReceiveCrateOpened` with payloads built here from the host's client id. A state message and a crate-opened message that
  end before the crate total leave all 11 state values the client holds as they were; a state message without the appended
  Stranger target (an older host's) applies every value with target -1, and a whole one applies its target too.

`LobbyTableChecks` adds nine rows across a lobby change, then runs the seven rows of `EffectRollChecks` (below), inside `ContractTableChecks`' fixture (`InFixture`, on its default
config and first seed tuple). The first five are on Contracted's contract table: a row ends the lobby the way
`GameNetworkManager.Disconnect`'s postfix ends it for the table (`MoonContractRunGate.NoteDisconnect`, then
`MoonContractState.ResetRunState()`, then `ClearForcedContracts(-1, lobbyEnd: true)`; the postfix's other steps touch no table
and are not run) and starts the next lobby by activating a new `FixtureRound`, so `StartOfRound.Awake` runs with every
`StartOfRound.Awake` prefix `StartOfRoundPatches` declares (found by its Harmony attributes, none on a build without one) and
with vanilla's `Awake`, `OnEnable`, `OnDisable` and `OnDestroy` skipped after them; an error or exception Unity logs during it
fails the row. Rows six to eight call that postfix itself, every step of it, found by its Harmony attributes on
`StartOfRoundPatches`; the ninth calls the `RoundManager.Update` postfix of `MoonContractRuntimePatch`. A client is a
`NetworkManager` made listening and the singleton, never a server; the host has no singleton. When a row ends,
`NetworkManager.Singleton`, the fixture round's level and seed and every static of the 36 classes it writes are back: the
table's, the lobby end's, each class `ResetRunState` resets directly, and what the postfix's other steps write (the round
stats with the two XP stores and the note contributions they clear, the round-end report state, the catch reporter's reported
sites, the two Blacksite monster ledgers, the monster capability table's log-once latch, Core's staged quota outcome, the
runtime pass's landed-edge state and the contract card manager's instance). A class further down only gets the reset values it
already holds in the fixture.

- `HostTableEndsWithTheLobby`: the host's `GetContractForLevel` on an empty table rolls one (logged, so the read is live), a
  route lock and a forced contract go on it, and the lobby ends with no forced contract left. The same read after the end logs
  what it found; after the next lobby's `Awake` the table holds no entry, no lock and no roll key, and that lobby's first read
  rolls a fresh table without the last lobby's lock.
- `ClientTableEndsWithTheLobby`: a host `ContractAssignments.v3` snapshot built here (the count, then each level's index,
  contract and flags, then a 0 for no LGU trailer) fills a client's table. After the lobby's end the read as a client that
  stopped listening logs what it found; after the next lobby's `Awake` the table is empty and, before any host snapshot or
  `ChangeLevel` lock, a listening client reads `None` on every moon and its current contract is unresolved (a real join's
  `ChangeLevel` locks the client's own `None` for the current moon, which resolves it).
- `LatchedResetKeepsTheNextLobbyTable`: after the next lobby's `Awake` a host snapshot fills the table again, and
  `ResetRunState` with the disconnect latch set leaves every entry and lock as it was.
- `DisconnectLatchEndsWithTheLobby`: the lobby's end sets the disconnect latch and the next lobby's `Awake` releases it, so
  `ShouldRunRuntimePass(true, Disconnecting)` is true again.
- `RoundResetGuardEndsWithTheLobby`: a client resets a round and the lobby ends; after the next lobby's `Awake`,
  `ResetRunState(deferEntityTeardown: true)` on the same seed and level (a weekly challenge moon) still runs, so a round
  contract the row set goes back to `None`.
- `FailingDisconnectStepKeepsTheLaterSteps`: on the host, a rolled table gets a forced contract and the round's contract is set
  to `Survey`; a Harmony prefix the row adds and removes makes `MoonContractRoundEndState.AbandonPerformanceReport` throw. The
  postfix returns, the run reset before that step has set the round's contract to `None`, the forced contract restore after
  it leaves no force, and `ContractsBootstrap.Log` printed exactly one Warning carrying the injected exception.
- `EveryFailingDisconnectStepKeepsTheLaterSteps`: on the host, the five targets of the postfix's wrapped steps
  (`MoonContractState.ResetRunState`, `MoonContractRoundEndState.AbandonPerformanceReport`, `BlacksiteMonsterTargeting.Reset`,
  `ContractHUDManager.Hide`, `MoonContractState.ClearForcedContracts`) each get a Harmony prefix the row adds and removes that
  counts the call and skips the original; the row makes each one throw in turn. The card step runs only with a card manager,
  so the row sets a `ContractHUDManager` that never woke (a component added to an inactive `GameObject` runs no `Awake`) as the
  instance. For each failing step the postfix returns, every target ran once, and `ContractsBootstrap.Log` printed exactly one
  Warning carrying the injected exception and that step's failure text.
- `RoundStatsEndWithTheLobby`: a client's round stats hold one crewmate (client 7, two kills); after the postfix they hold none.
- `FailingRuntimeStepKeepsTheLaterSteps`: on a listening client with the disconnect latch released, the ten steps of
  `MoonContractRuntimePatch`'s `RoundManager.Update` postfix (`MoonContractState.UpdateActiveContractMechanics` through
  `ObjectiveHintRuntime.UpdateRuntime`) and `MoonContractLguBridge.TickPendingApply` each get a prefix that counts the call and
  skips the original; the first step's prefix throws instead. The postfix returns, each of the nine later steps ran once, and
  `ContractsBootstrap.Log` printed exactly one Warning carrying the injected exception and naming
  `Runtime contract update failed in MoonContractState.UpdateActiveContractMechanics`. A failing text names the steps that did
  not run once.

`EffectRollChecks` rows read `MoonContractState`'s rolled effect packages (`EffectRolls`, one roll per level, and
`_landedEffectRollKey`) on the host (no singleton; `ClientNeverRolls` on a listening client) through `GetContractEffectSummaryForLevel`, with the reward and penalty
lists bound on scratch config entries that are put back after each row:
- `EffectRollsEndWithTheLobby`: a roll for every level with a contract; after the next lobby's `Awake` the store is empty and the landed key is -1.
- `RouteLockKeepsTheEffectRoll`: a pass with `clearLocks: false` keeps the route-locked level's roll instance and drops an unlocked level's.
- `DisabledContractDropsItsEffectRoll`: `DisableCurrentContractForRound` leaves the current level no roll and another level's stays.
- `LandedRollIgnoresAConfigEdit`: after `PrimeCurrentContractForRound`, a list edit leaves the landed level's roll, plan and text, while an unlanded level rolls the edited list.
- `NewOrbitRollsTheLandedLevelAgain`: a pass with `clearLocks: true` clears the landed key and the landed level reads a new roll from the edited list.
- `ClientNeverRolls`: a listening client's summary reads store no roll.
- `XpPackageRollsOnlyWhileUpgradesCanPay`: with the levels given two risk tiers (the first contract level D, every other
  level S) and `ContractEffectRuntime._rewardXp` swapped for a bridge over a stand-in `ProgressionApi` answering no, no
  level's roll holds the all-tier `xp` package; answering yes, the D level (its tier lists only credits) keeps its roll
  instance and every S level rolls the `xp` package. The bridge and every level's `riskLevel` are put back after the row.

`SideObjectiveNetwork.EnsureNetworkHandlers` has no row: its first registration resets the side objective's whole run state
(`SideObjectiveRuntime`, both Wesley sources, `WesleyPropReservations`, `SideObjectiveSight`), the statics of five more classes.
Not covered: a host or join over a real transport, a message reaching a registered handler, a client's replay request (it
needs a connected client) and the late-join resend (it needs a server).

## The contract assignment table (`ContractTableChecks`, `-Check ContractTable`)

`-Check ContractTable` (a focused group, not in All) proves that Contracted's host roll gives the same contract table for a fixed
set of inputs. For every config and seed tuple below it sets the inputs, calls the real
`MoonContractState.RefreshAssignments(reason, force: true, clearLocks: true)` with `NetworkManager.Singleton` null (the host
path; nothing is sent) and writes one line to `contract-table.txt` beside `results.txt`:
`<config> q=<quotas met>/<days left>/<quota> map=<map seed> save=<save> | <key>=<contract> ... | locked=<keys or -> | noContract=<indices or ->`,
every `Assignments` key in ascending order, after one `moon <index> id=<levelID> <name>` line per moon. `SameTable` then compares
the file with the table checked in as `ContractTableExpected.Table` and on a mismatch names the first ten differing lines
(`line N (<config and inputs>): <expected token> -> <actual token>`). With `Y4NGZ_CONTRACT_TABLE_DUMP=1` in the environment of
`RunNative.ps1` (the Unity process inherits it) the group only writes the file and logs `PASS ContractTable dump written: <path>`;
pasting that file unchanged into `ContractTableExpected.Table` is how the expected table is made. The group also logs the line
count per level of everything `ContractsBootstrap.Log` printed over the rolls and each Warning or Error once with its count; it
asserts none of them. Every Contracted and Core member is reached by name. When the group ends the four game singletons,
`NetworkManager.Singleton`, the tags it added, the LethalConstellations config file and every static of `MoonContractState`,
`ContractsBootstrap`, `QuotaSyncNetwork`, `MoonContractShipMonitor`, `ContractConfigWarnings`, Core's `SpecialMoonRule` and
`LogGate` are back (the `SecondLobbyChecks` snapshot).

The fixture: three DunGen interiors, each one tile prefab. Interior 0 is Blackout-capable through a `Light` under a child tagged
`PoweredLight`, interior 1 is not (an untagged lamp, and its `PoweredLight` child's only light is tagged `IndirectLightSource`),
interior 2 is capable through an `Animator` under a `PoweredLight` child. Thirteen moons (index: name, interiors as id:rarity):
0 Lumen 0:100; 1 Offset with levelID 40 and 2:100 (no moon sits at index 40, so its pick also lands under key 40); 2 Murk 1:100;
3 Mixed 0:50, 1:50; 4 Dormant 0:0, 1:100; 5 Zeroed 0:0, 1:0 (kept in the roll by the Special Moons entry `-Zeroed`); 6 Bare with
no interior list; 7 Hollow with an empty one; 8 `71 Gordion`; 9 Quiet, which spawns no enemies or scrap; 10 Twin Alpha and
11 Twin Beta 1:60, 2:40; 12 Vega 0:70, 1:30. The inputs: quota states 0/3/130, 1/2/236 and 3/0/600, map seeds 2024, 77777,
20261114 and 4242, saves `LCSaveFile1` and `LCSaveFile2`, 24 tuples per config. Each config starts from the defaults written out
on a fresh, never saved `ConfigFile` (No Contract Weight 2, every Selection Weight 1, every contract enabled from quota 0, every
list and both weight strings empty):

- `default`.
- `blackout-only`: every weight 0 but Blackout Audit's, so a moon shows `BlackoutAudit` exactly where Blackout is assignable.
  It shows on every map seed on all moons but Murk, Dormant, `71 Gordion` and Quiet.
- `moon-weights`: `Lumen: Survey=6, None=0; Twin Beta: Payload=5, Whistleblower=0`.
- `constellation`: a LethalConstellations file `Lyra: Vega; Orion: Lumen, Twin Beta`, the constellation weights
  `Lyra: Survey=6; Orion: None=0, ShadowRaid=4` and Survey allowed only in Lyra.
- `moon-lists`: Whistleblower weight 4 allowed only on Lumen, Mixed and Twin Alpha; Payload weight 4 denied on Murk and Vega.
- `unlock`: Shadow Raid weight 4, unlocked after two quotas.
- `blackout-disabled`: Blackout Audit disabled.
- `locked-reroll`: roll, lock Offset (index 1), move to the next quota state and roll again keeping the lock; the line is the
  second roll and prints the first roll's inputs.
- `constellation-rewrite-fileA` and `-fileB`: Survey allowed only in Lyra with `Lyra: Survey=6, None=0`; each tuple rolls on a
  file listing `Lyra: Vega` and then on one rewritten to `Lyra: Lumen, Mixed` with a later write time.
  `RewrittenConstellationFileIsRead` fails when a roll puts Survey on a moon only the other file lists in Lyra.

Check mode then rolls `blackout-only` once per Blackout row on 0/3/130, `LCSaveFile1` and map seed 20261114 (a pick from that
seed lands on Mixed's non-capable interior 1); each names the moon, seed and pick. `BlackoutOnMixedMoonWhereGuessMissed`: Mixed
shows `BlackoutAudit`; `NoBlackoutOnNonCapableOnlyMoon`: Murk does not; `NoBlackoutWhenCapableInteriorHasRarityZero`: Dormant
does not; `BlackoutOnEmptyInteriorListWithCapableInteriorZero`: Hollow does.

The table takes 264 rolls and 240 lines. A row about one moon's pick builds on `Configure`, `SetInputs`, `Roll` and `PickOn` inside
`Run`'s fixture. Not covered: a client's roll (clients take the host's snapshot), the snapshot message, Lategame Upgrades contracts
(refused while that mod is absent) and the forced-contract overlay. Run it against a candidate's Debug DLLs with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\BlacksiteLandingCombatChecks\RunNative.ps1 `
  -ProjectDirectory <scratch project> -Check ContractTable `
  -CompanyAssembly src\Y4NGZCompany\bin\Debug\Y4NGZCompany.dll -CoreAssembly src\Y4NGZCore\bin\Debug\Y4NGZCore.dll `
  -ShipBundlePath runtime-assets\blacksite-ship.bundle -ContractsBundlePath runtime-assets\lgucontracts.bundle `
  -EquipmentBundlePath runtime-assets\blacksite-equipment.bundle -TimeoutMinutes 20
```

## Tile graph hops (`BlackoutTileGraphChecks`, `-Check TileGraph`)

`-Check TileGraph` (a focused group, not in All) proves that the Blackout breaker zones and the shared facility graph read the same hop
distances off a generated dungeon for fixed tile sets. Each set is real `DunGen.Tile` components under one inactive holder: a placement
with known world bounds (20 m cubes), `UsedDoorways` of real `Doorway` components whose `ConnectedDoorway` is a doorway on the neighbour.
Production reads them through its own path, `RoundManager.Instance.dungeonGenerator.Generator.CurrentDungeon.AllTiles`: the group installs
a `FixtureRoundManager` whose `RuntimeDungeon` generator holds a `Dungeon` over the tile list (no `RoundManager.Awake` runs) and puts
`RoundManager.Instance` back after every set. DunGen has no public way to place a tile, so the fields behind `Tile.Placement`,
`TilePlacementData.Bounds`, `Doorway.Tile`, `Doorway.ConnectedDoorway`, `Dungeon.AllTiles` and `DungeonGenerator.CurrentDungeon` are
written by reflection; a Harmony prefix skips `Doorway.OnValidate`, which the editor runs when a Doorway is added and which needs a
DunGenSettings asset the project does not have. The Company types (`BlackoutTileGraph`, `BlackoutBreakerZone`, `FacilityTileGraph`) are
internal and reached by reflection: `BlackoutTileGraph.TryBuild(List<BlackoutBreakerZone>)`, `HopsFromZone`, `Method`, `TileCount`, and
`FacilityTileGraph.TryBuild()`, `TileCount`, `FindTile`, `HopsFrom`, `HopsTo`.

Every set logs one line and compares it with a literal in `BlackoutTileGraphChecks.Expected`: `PASS TileGraph/<set>: method=tile-graph
tiles=<n> hops=[<zone>:<probe>=<hops>,..] ; facility tiles=<n> find=[<probe>=<tile>,..] hopsFrom=[<start>:<h0>|<h1>..,..]
hopsTo=[<start>><probe>=<hops>,..]`. A mismatch is listed with the set name, expected and actual, after every set has run. A zone
index the graph never built reports 100000 (`99:<probe>`); the facility graph reports -1 for the same cases, and starts -1 and
`TileCount` give a table of -1. The sets: `Chain5`; `Ring6`; `BranchT` (a T); `ChainWithIsland` (a chain of four and an unreachable pair);
`ZoneStartsOutsideEveryTile` (starts that take the nearest tile); `RepeatedPositions` (two zones at one position, a zone start another
probe repeats, probes asked twice: the position cache); `DuplicateZoneIndex` (the later start replaces the earlier); `OneWayDoorway` (only
one tile lists the doorway: hops follow the listing tile); `StrayDoorways` (a null entry, a doorway to nothing, to a tile outside
AllTiles, to its own tile, and a repeat: none change a hop); `NullTileEntries`; the null cases `NoRoundManager`, `NoDungeonGenerator`,
`NoCurrentDungeon`, `ZeroTiles` (every build is null, the facility graph too), `NullZones` and `EmptyZones` (the Blackout build is null,
the facility graph builds); and two facility-only sets, `PlacementlessMiddleTile` (a tile without a placement leaves the graph and breaks
the chain it sat in) and `AllPlacementless` (no graph). The group ends with `PASS TileGraph (<n> cases)`. Run it against a
candidate's Debug DLLs with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\BlacksiteLandingCombatChecks\RunNative.ps1 `
  -ProjectDirectory <scratch project> -Check TileGraph `
  -CompanyAssembly src\Y4NGZCompany\bin\Debug\Y4NGZCompany.dll -CoreAssembly src\Y4NGZCore\bin\Debug\Y4NGZCore.dll `
  -ShipBundlePath runtime-assets\blacksite-ship.bundle -TimeoutMinutes 20
```

## Container placement search (`BreachContainerPlacementChecks`, `-Check ContainerScan`)

`-Check ContainerScan` is a focused group, not in All. It drives Shadow Raid's procedural container search,
`BreachContainerPlacer.TryResolveBudgeted`, from start to finish on tile scenes built with CartRoutes' helpers: `PayloadCartRouteChecks.NewTile`,
`Seal`, `Span`, `BakeAgent`, `MainDoor`, `BuildCapScene` and `BuildNoFitScene`. The tiles are layer 8 boxes on `DunGen.Tile` components,
baked with the vanilla agent. The main door is a `FixtureEntrance` (entrance 0), which `InteriorAnchorService` validates.

Production reads the dungeon through `RoundManager.Instance.dungeonGenerator.Generator.CurrentDungeon.AllTiles` and the physics mask through
`StartOfRound.Instance`. For each case the group installs, under one inactive holder:

- a `FixtureRoundManager` whose `RuntimeDungeon` generator holds a `Dungeon` over the case's tiles;
- a `FixtureRound` with the vanilla `collidersAndRoomMaskAndDefault` (1107298561).

It puts both singletons back after the case. `Dungeon.AllTiles` and `DungeonGenerator.CurrentDungeon` are written by reflection.
A Harmony prefix skips `Doorway.OnValidate`.

The search spends an 8 ms budget per call, and its grid build yields every 3 ms. Both read `Stopwatch.GetTimestamp`. A second Harmony
prefix replaces that clock for the whole group, so the calls a search takes no longer follow the machine's speed:

- Held still (most cases), the scan ends in the first call and each later call finalizes one container.
- Ticking 1 ms at every read (the `Sliced` cases), the collect, the grid builds and the fits are spread over many calls and resumed, and the
  search has to place exactly what the held clock places.

A self-test checks that the clock held, and the group fails if the clock does not run again afterwards. Before and after every case the group
calls `BreachContainerPlacer.ResetScanState`, `InteriorAnchorService.ResetRunState` and `InteriorPlacementService.ResetRunState`, and
releases every placement with `ReleaseReservation`.

Each case calls the search until it reports the scan complete. It then logs one line and compares it with a literal in
`BreachContainerPlacementChecks.Expected`:

`PASS ContainerScan/<case>: placed=<n> tile=<name> pos=<x,y,z> yaw=<deg> rot=<x,y,z,w> size=<size> score=<s> entrancePath=<m> routeClearance=<m> reserved=<bool> group=<n>[<labels>] ; ... result=<bool> counts=[<LastSearchCounts>] calls=<n>`

A `Sliced` case drops `passes`, `gridSteps`, `deferredFits` and `calls` from the compared text, since they follow where the calls split.
They are logged after it as `spread=[...]`, and the case fails unless the search took more calls than a held clock would.

With nothing placed the line starts `tile=<none> placed=0`. Floats are printed round-trip. A mismatch is listed with the case, the expected
line and the actual line after every case has run. Each case also checks its own premises: the tile, the container count and the claims.

The cases:

- `SingleRoom`: one medium container in StorageRoom. The room has no doorways, so the route clearance is 0.
- `Doorways`: the same room with two used doorways. The container turns to face the east doorway and keeps a 1 m route.
- `TwoContainers`: the first container's rectangle is burned and the room is refitted for the second.
- `ClaimedCentre`: a claim sits at the room's centre. The first reservation is refused, and the retry stands the container beside the claim.
- `BestNotFirst`: SmallRoom is nearer the door and scanned first, but holds only the small container. The farther LargeRoom wins with the medium one.
- `NothingFits`: CartRoutes' NoFit scene. Nothing is placed.
- `PastTheTileCap`: CartRoutes' PastTheTileCap scene. The 24-tile scan cap stops inside the 25 closets, before LoadingHallway, and nothing is placed.
- `WidenToTransit`: the same scene with two closets. No room fits, so the search widens to the hallway and places the small container.
- `SlicedBestNotFirst`, `SlicedPastTheTileCap`, `SlicedTwoContainers`: those three scenes with the ticking clock. The placements and the
  slice-independent counts match their held-clock cases; on the base DLLs the search took 27, 329 and 18 calls, and the cap scene deferred 11 fits.

The group ends with `PASS ContainerScan (<n> cases)`. Run it against a candidate's Debug DLLs with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\BlacksiteLandingCombatChecks\RunNative.ps1 `
  -ProjectDirectory <scratch project> -Check ContainerScan `
  -CompanyAssembly src\Y4NGZCompany\bin\Debug\Y4NGZCompany.dll -CoreAssembly src\Y4NGZCore\bin\Debug\Y4NGZCore.dll `
  -ShipBundlePath runtime-assets\blacksite-ship.bundle -ContractsBundlePath runtime-assets\lgucontracts.bundle `
  -EquipmentBundlePath runtime-assets\blacksite-equipment.bundle -TimeoutMinutes 20
```
