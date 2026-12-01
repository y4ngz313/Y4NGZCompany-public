# Battery sabotage regression fixture

Issue #1560, slice S10. Run from the repository root:

```powershell
dotnet run --project tests/BatterySabotageRegression -c Debug
dotnet run --project tests/BatteryAttackerScanRegression -c Debug
```

The console prints one `PASS` or rule-specific `FAIL` per sabotage/noise row and returns nonzero if any row fails. `tests/run-regressions.ps1` discovers this project automatically and runs it in Debug by default.

## Production code, not a policy copy

The project links the real `BatterySabotageDirector`, `BatterySabotageRoutePatches`, `ExternalBatteryStation.Contact`, `ShipOwnedColliders`, `BatteryAttackerEligibility`, `BatteryAttackerNames`, `BatteryExteriorPlacement`, and `BatteryNoiseTrigger` sources. HarmonyX resolves the actual private Masked/Dog/Hawk prefix methods and station contact/nudge methods into delegates.

`Stubs.cs` supplies only engine/vanilla/bootstrap/controller boundaries: deterministic random values and time, controllable physics results, navigation/search/sync observations, battery availability/stand position, and the outgoing request sink. `Physics.Hits` holds per-row hits in reported order; `RaycastNonAlloc` copies into the caller's array without filtering the layer mask or allocating, records that array as `LastBuffer`, and increments `RaycastCalls`. The boolean `Linecast` reports whether any hits exist; the retained `out RaycastHit` overload returns the nearest hit by distance for red-on-base compatibility. Transform ancestry and attached components model Unity boundaries, not ship-ownership policy. Network IDs deliberately differ from Unity instance IDs. No target, route, contact or hearing decisions are reimplemented in the fixture. Each row starts with a fresh world and clears prior director entries and physics observations; the simulated clock only advances.

## Rows

| Row | Consumer-visible rule |
| --- | --- |
| S01 | Clients neither roll nor create target state; neither Masked prefix rolls; the server ambient tick acquires the same enemy. |
| S02 | A same-round restore re-arms neither a failed roll nor a newly spawned enemy; only round reset permits both to target again. |
| S03 | Round reset clears the target and re-arms a surviving enemy. |
| S04 | Unavailability clears targets on the server tick and increments the version. Version is checked before the query's lazy clear can hide a broken tick. |
| S05 | After warming a 16-entry cull buffer, a mixed 32-entry cleanup allocates zero bytes, removes exactly the dead enemies and retains all 16 survivors. Only the production cleanup call is inside the allocation window. |
| S06 | A full snapshot carries exactly the targeted network IDs; a fresh client mirror applies it; removing a Masked target restores a vanilla search and releases its stopped agent. |
| S07 | A client force request never sets local target authority; requests throttle for one second; non-owner requests are rejected by the server and current-owner requests are accepted. |
| S08 | Even an actively targeted enemy cannot hit through an unrelated collider; a clear linecast permits the same contact. |
| S09 | A Dog stops roaming, enters alerted routing with suspicion at least three, holds at the stand and releases to vanilla on chase or target clear. |
| S10 | A Hawk suppresses vanilla only while routing, applies the destination/speed/sync, holds at the stand and releases on threat or target clear. |
| S11 | Suppressed Masked intervals still synchronize position, while travelling and while stopped. |
| S12 | Station nudges do not overwrite Dog/Hawk destinations but still route Masked. |
| S13 | A MouthDogAI subclass inherits eligibility; the ambient tick never rolls an unconfigured CrawlerAI. |
| S14 | A battery target inside the radius pauses its contact while stunned, in a special animation, a Dog chasing (state 2) or a Hawk focusing a threat (state 2), keeps its target and resumes afterwards; the server pauses a client-owned Masked beside a visible player inside the distraction range by its own reading of the rule and resumes it once the player passes the resume distance. |
| [1760-W13S1-R1] | With the hangar doors open, a visible player inside the ship within the distraction range distracts a Masked at the stand, and the server pauses a client-owned Masked beside them. |
| [1760-W13S1-R2] | With the doors closed, a player inside the ship does not distract a Masked outside it, and the server lets a client-owned Masked at the stand keep sabotaging. |
| [1760-W13S1-R3] | A player outside the ship distracts with the doors open or closed; past the resume distance the hold ends and a client-owned Masked sabotages again. |
| [1760-W13S1-R4] | Closing the doors between a Masked outside and its inside distraction releases the hold; the Masked keeps its battery target and sabotages again. |
| [1760-W13S1-R5] | A Masked inside the ship keeps its inside distraction when the doors close, and a fresh Masked inside the closed ship acquires that player. |
| [1760-W13S1-R6] | An inside distraction with the doors open hands an owner Masked to vanilla's chase of that player (state 1) and releases an owner Dog's stand hold to vanilla. |
| S15 | A routed Hawk submits its stand once and does not resubmit an unchanged one; after an ownership loss and reacquisition inside the 15 s refresh (agent path dropped away from the stand), or with its agent heading more than 0.5 m elsewhere, the next routed interval submits it again. |
| S16 | At `MaxBatteryTargets` the server refuses a forced or rolled new target and the replicated snapshot stays within the cap; a freed slot takes the refused enemy. |
| S17 | A layer-0 hull collider two levels below the ship root does not block contact. |
| S18 | Scene-rooted furniture with `AutoParentToShip` on its parent does not block contact. |
| S19 | A scene-rooted layer-26 selection collider without `AutoParentToShip` does not block contact. |
| S20 | A scene-rooted layer-0 collider outside the ship blocks contact. |
| S21 | A scene wall behind a ship hit still blocks contact. |
| S22 | A nearer scene wall still blocks when an unsorted hit buffer reports the farther ship hit first. |
| S23 | Enemy-body, scene-rooted station and ship-hull hits together do not block contact. |
| S24 | A saturated buffer fails closed with a wall after 64 hull hits, reuses the same array, and allocates zero bytes across the warmed full-buffer and S23 full-scan calls. |
| N1 | Non-Dog hearing uses the configured range. |
| N2 | Reachable player targets and engaged Dog/Hawk states exclude noise targeting; Masked chase state and Bundy reachability retain their intended meanings. |
| N3 | The global cooldown reopens exactly at its deadline and resets cleanly. |
| N4 | Dog hearing uses dispatch range and wall attenuation; closed-ship quiet noise is filtered and loud noise has half range for Dog and Hawk. |
| N5 | Noise selects the nearest eligible listener, skipping existing targets, Mimic/unknown kinds, dead and indoor enemies. |
| N6 | First armed observation primes the door baseline; grace-period changes update it without deferred noise; post-grace changes emit once; re-arming starts a new grace. |
| N7 | Sender throttling is independent per sender, reopens at its deadline and resets cleanly. |
| [1560-B2-R15] | Noise cannot force a target onto a spent battery; the same audible event can target it after the round latch clears. |

The added `S10 built-in eligibility` row in `BatteryAttackerScanRegression` covers Dog/Hawk/Masked class classification, Thumper exclusion, candidate eligibility without extra configuration, and existing case-insensitive Masked/Bundy/Mimic display-name behavior.

Vanilla anchors for the linked decisions: `EnemyAI.cs:540-561` (base interval position sync), `EnemyAI.cs:1735-1753,2298-2301` (a non-owner never runs `DoAIInterval` and has its agent disabled), `MouthDogAI.cs:148-152,254-285` (base interval and alerted-state search/decay), `MouthDogAI.cs:288-349` (chase and lunge states), `BaboonBirdAI.cs:879-920` (base interval before scouting), `MouthDogAI.cs:428-451` (occlusion and loudness threshold), and `RoundManager.cs:3941-3962` (closed-ship range/quiet filter). These refer to the session's decompiled `Assembly-CSharp-src`, not fixture stubs.

## Mutation proof handoff

The session artifacts under `run_4efb4668a5f3-S10/scratch/mutants/` contain `mutants.json` and `run-mutants.ps1`. The table has at least one production-source mutant per new row; N4 has separate quiet-filter, wall-attenuation, dispatch-range and closed-ship-range mutants. No mutant changes a test assertion.

Run the script through the test-runner only after source writers have stopped and Main has committed the implementation. It requires clean mutation targets, saves their current bytes and SHA-256 outside the worktree, demands a unique literal replacement, runs the named fixture through `tests/run-regressions.ps1 -Configuration Debug`, and restores/verifies the original bytes in `finally`. A proof requires both a nonzero suite exit and the expected named row failure; a compiler failure alone does not count. It runs clean baselines before mutating and both clean suites after restoration, with per-mutant logs and `summary.json` in its artifact output directory. Authoring the table is not evidence that the mutants have been executed.

## Not proven by this fixture

This is an offline boundary fixture, not a Unity or multiplayer acceptance test. It does not validate Harmony patch registration, named-message serialization/delivery, controller event wiring, late-join or ownership-transfer transport, actual NavMesh traversal, animations, audio, damage pulses, live collision layers, or client voice forwarding/host player-position validation. Those need the owning project's build, integration suites, network-state review and authorized live host/client verification.
