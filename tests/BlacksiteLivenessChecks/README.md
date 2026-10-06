# BlacksiteLivenessChecks

Headless suite for #1219 A5: no single predicate that cannot become true may freeze a Blacksite
round. Run it with `tests/run-regressions.ps1 -Suite BlacksiteLivenessChecks -Configuration Debug`
or `dotnet run --project tests/BlacksiteLivenessChecks`.

It links `BlacksiteWait.cs` and the Unity-free file that owns the one wait bound and the lift-off
fold (`BlacksiteExtractionSequence.cs`).

## Checks

a. **Catalogue.** Every `BlacksiteWaitKind` in `BlacksiteWaits.All` has a unique token, an owner, a
   predicate and a fallback (none `unknown`), and a finite positive `BlacksiteWaits.MaxSeconds`.
   **R2 A1d** (#1293): the catalogue holds exactly `{ShipReady}`; every other hold ends on its own
   event or on the progress ledger's answer. Its second row is the lift-off veto's fold
   (`BlacksiteLiftOffHolds.Of` and `.Rope`): a living, controlled player, an attached cart, cargo on
   the cable and the ship FIFO's holder hold the lift-off; a dead or uncontrolled player, an
   unattached cart, an enemy and any member do not.

b. **Deadline.** `BlacksiteWait.Open` refuses NaN, +/-Infinity, 0 and a negative bound. A wait
   opened for its `MaxSeconds` is not expired one float step before its deadline and is expired at it.

c. **Source scan.** Every hold in the per-tick owners is registered (rules below).

d. **Negative self-check.** An in-memory snippet with an untagged `if (!IsGrounded) return;` in a
   `Tick...` method, an untagged `while` on a predicate, a `// wait:` tag with an unknown token, an
   untagged block-form hold (`if (HookBusy) { Log("x"); return; }`) and a `// wait:` tag attached to
   no detected hold must each be flagged, so the scan cannot pass vacuously on either hold form or
   on a tagged hold that dropped out of detection. Tagged guards and guard-shaped text inside
   strings and comments must not be.

## The source scan

`LivenessScan.cs`. It is regex plus brace matching, not a parser.

1. **Root.** Walks up from the test binary (then the working directory) to the folder holding
   `Y4NGZCompany.slnx`.
2. **Masking.** Comments and string/char literal contents are blanked to spaces, keeping offsets
   and newlines; interpolation holes stay code. Brace and keyword matching run on the masked text;
   tags are read from the original lines.
3. **Scope.** A fixed list of per-tick hold owners:
   - `MoonEscalationState.UpdateBlacksiteExtraction`
   - `BlacksiteShipController.TryBeginDepartureServer`
   - every method whose name starts with `Tick` or `Update` in `BlacksiteShipController.cs` and
     `BlacksiteShipController.Rendezvous.cs`
   - `BlacksiteShipController.RecoverCargoContainer`, which `TickRendezvousServer` calls every tick
     once the lift is clear
   - `BlacksiteSoldierAI.UpdateExtractionRoute`
   - `BlacksiteMotionMonitor.TickMember` (`BlacksiteMotionMonitor.Server.cs`; its `TickSquad` was
     deleted with the squad stall rule, #1271 S1)

   `BlacksiteResourceLease.cs` is not scanned: it is pure policy (the lease vocabulary and the
   per-kind bounds) with no per-tick owner and no hold of its own. #1293 R2: no lane but the
   Elevator car carries a bound; that rule and the lanes are driven headlessly in
   `BlacksiteJobLifecycleRegression`.

   A method is a declaration with at least one modifier (`private`, `internal`, `static`, ...) and
   its body is found by brace matching. A named method that is not found fails, and each
   Tick/Update file must yield at least one method, so a rename cannot drop a scope silently.
4. **Holds.** Inside scope, a hold is a guard whose condition (balanced parentheses) reads a hold
   predicate as a whole identifier:
   - a `while (...)` loop;
   - an `if (...) return...;` (the single statement after the condition is a return);
   - an `if (...) { ... return...; }` block whose last statement is a return.
5. **Tags.** Each hold carries a trailing `// wait:<token>`, where the token is in
   `BlacksiteWaits.All`, or `// not-a-wait: <reason>`, where the reason names what bounds it or
   why nothing is held. The tag may sit on any line from the keyword to the end of the guard's
   head (the return's semicolon, or the block's open brace), or on the block's closing return
   line. An untagged hold fails with `file:line`. A `// wait:` tag anywhere in a scoped method that
   names an unknown token also fails, and so does any `// wait:` or `// not-a-wait:` tag in a scoped
   method that is attached to no detected hold.

### Hold predicates

`IsGrounded`, `CargoReadyForDeparture`, `Occupied`, `DoorwayOccupied`, `LadderHold`, `LiftOffVetoed`,
`CableClearFor`, `RopeFootClear`, `SquadOffShip`,
`MembersAboard`, `PlayerAboardShip`, `RappelUsedByPlayer`, `HookBusy`,
`PassageProven`, `HasBoardedShip`, `NotifyMemberBoarded`, `Admitted`,
`DepartureVerdict`, `Hold`, `Expired`, and the members and locals holds are also written through:
`OwesLowering`, `ready` (the local `TickCargoLoweringServer` builds from `PassageProven` and
`IsGrounded`), `_cargoMotion`, `TryHoldCargoCableLane`, `SoldierDeploymentPending`,
`TryBeginDepartureServer`, `StationLeave`.

#1233 S4: the hover station hold (`StationLeave`) ends on live presence - nobody aboard by the
ship's one aboard answer (`MembersAboard`) for the grace, and no physical veto - and (#1262 P2) the
boarding hold ends on every living member aboard or every unboarded member stranded (no route, no
session); both are tagged `not-a-wait`, not waits.

The list is `LivenessScan.Predicates`. Adding a hold predicate to production means adding it there
and here.

### Limits

Guards outside the scoped methods are not scanned, even when a scoped method calls them. A hold
written some other way, such as a `continue` or a flag set for a later tick, is not detected. The
scan reads text, so a `not-a-wait` reason is not checked for truth; review checks it.
