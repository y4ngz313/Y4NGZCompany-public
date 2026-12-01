# BlacksiteLivenessChecks

Headless suite for #1219 A5: no single predicate that cannot become true may freeze a Blacksite
round. Run it with `tests/run-regressions.ps1 -Suite BlacksiteLivenessChecks -Configuration Debug`
or `dotnet run --project tests/BlacksiteLivenessChecks`.

It links `BlacksiteWait.cs` and the Unity-free file that owns the one wait bound and the lift-off
fold (`BlacksiteExtractionSequence.cs`), and executes them.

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
