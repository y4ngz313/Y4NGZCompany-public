using Y4NGZCompany.Contracts.Payload;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1305 J2: the one release door's policy, driven through BlacksiteObjectivePolicy.DecideRelease as
// BlacksiteObjectiveManifestController.Release calls it, and read the way Release applies it: the record goes
// Unavailable when AvailabilityAfter(Withdrawal) says so, and RetryAt (NaN = cleared) is the record's retry.
// No cause benches the holder any more (the 5 s / 30 s _operatorRetry is gone), so RetryAt is also the time
// the same holder can take the record again: the decision has no other clock.
// #1305 K2 (R31): only the motor can declare a cart immovable. Release passes the cart's proof and its blocker kind;
// only a Carried PlanRefused/NoProgress refusal whose blocker is Physical feeds the stuck memory, a Door or WrongLeg
// refusal (and every PortalRefused) is waited out, and a Reserved release never touches the cart's memory.
static class ReleaseDoorChecks
{
    private const float Now = 100f;
    // The cart's half extent the manifest passes as samePoseMetres (PayloadCartController.NpcStuckSamePoseMetres).
    private const float SamePose = .5f;

    private enum Retry { Cleared, Floor, Backoff }

    internal static void Run(Action<bool, string> check)
    {
        PolicyTablePerCause(check);
        SamePoseLatchWritesOff(check);
        ProofReadmitsWithoutBench(check);
        DoorWaits(check);
        WrongLegWaits(check);
        ReservedNeverWritesCart(check);
    }

    // A release of an open attempt on a mission objective no ship device reaches: Carried unless reserved, inside the
    // facility unless outside. routeProven and blocker are the cart's proof and its blocker kind as Release passes them.
    private static BlacksiteReleaseDecision Release(BlacksiteReleaseCause cause, BlacksiteObjectiveAttempts history, float now,
        bool? routeProven, PayloadCartBlockerKind blocker, float x, float y, float z, bool outside = false, bool reserved = false)
        => BlacksiteObjectivePolicy.DecideRelease(cause, history, now, reserved, attemptOpen: true, missionObjective: true,
            routeProven, blocker, x, y, z, SamePose, outside, shipCanLift: false);

    private static bool Unavailable(BlacksiteReleaseDecision d)
        => BlacksiteObjectivePolicy.AvailabilityAfter(d.Withdrawal) == BlacksiteObjectiveAvailability.Unavailable;

    private static BlacksiteObjectiveAttempts WithFailures(int prior)
    {
        var history = new BlacksiteObjectiveAttempts();
        for (int i = 0; i < prior; i++) history.Close(BlacksiteAttemptOutcome.Failed);
        return history;
    }

    // Row 1: one row per cause against an explicit table. Each cause runs on a fresh history and on one that already
    // holds three failures, so a Failed close's retry has to be the longer of the 2 s floor and the attempt backoff
    // (1 s at failure 1, 12 s at failure 4), an Interrupted one stays on the floor whatever the backoff, and
    // Delivered clears the history but keeps the floor (a ship device may still hold the cart). #1305 K2: a refused
    // portal is waited out like a door (Interrupted, Available, the floor), never latched.
    private static void PolicyTablePerCause(Action<bool, string> check)
    {
        var table = new Dictionary<BlacksiteReleaseCause, (BlacksiteAttemptOutcome Outcome, BlacksiteObjectiveCloseCause Close, Retry Retry, bool Unavailable)>
        {
            [BlacksiteReleaseCause.PlanRefused] = (BlacksiteAttemptOutcome.Failed, BlacksiteObjectiveCloseCause.NoCartRoute, Retry.Backoff, false),
            [BlacksiteReleaseCause.NoProgress] = (BlacksiteAttemptOutcome.Failed, BlacksiteObjectiveCloseCause.ProgressBudget, Retry.Backoff, false),
            [BlacksiteReleaseCause.Threat] = (BlacksiteAttemptOutcome.Interrupted, BlacksiteObjectiveCloseCause.Interrupted, Retry.Floor, false),
            [BlacksiteReleaseCause.Separated] = (BlacksiteAttemptOutcome.Failed, BlacksiteObjectiveCloseCause.ProgressBudget, Retry.Backoff, false),
            [BlacksiteReleaseCause.Stunned] = (BlacksiteAttemptOutcome.Interrupted, BlacksiteObjectiveCloseCause.Interrupted, Retry.Floor, false),
            [BlacksiteReleaseCause.PlayerTook] = (BlacksiteAttemptOutcome.Interrupted, BlacksiteObjectiveCloseCause.Interrupted, Retry.Floor, false),
            [BlacksiteReleaseCause.PortalRefused] = (BlacksiteAttemptOutcome.Interrupted, BlacksiteObjectiveCloseCause.Interrupted, Retry.Floor, false),
            [BlacksiteReleaseCause.Delivered] = (BlacksiteAttemptOutcome.Completed, BlacksiteObjectiveCloseCause.Completed, Retry.Floor, false),
            [BlacksiteReleaseCause.HolderLost] = (BlacksiteAttemptOutcome.Interrupted, BlacksiteObjectiveCloseCause.Interrupted, Retry.Floor, false),
            [BlacksiteReleaseCause.ApproachRefused] = (BlacksiteAttemptOutcome.Interrupted, BlacksiteObjectiveCloseCause.ApproachUnreachable, Retry.Floor, false),
        };
        var causes = Enum.GetValues<BlacksiteReleaseCause>();
        check(causes.Length == 10 && table.Count == causes.Length,
            $"#1305 J2 PolicyTable: the table names {table.Count} causes and the enum has {causes.Length}; a cause was added or dropped");
        foreach (int prior in new[] { 0, 3 })
        foreach (var cause in causes)
        {
            check(table.TryGetValue(cause, out var want), $"#1305 J2 PolicyTable: cause {cause} has no expected row");
            var history = WithFailures(prior);
            var d = Release(cause, history, Now, null, PayloadCartBlockerKind.None, 0f, 0f, 0f);
            float backoff = Now + (prior == 0 ? 1f : 12f);
            float wantRetry = want.Retry == Retry.Cleared ? float.NaN
                : want.Retry == Retry.Floor ? Now + 2f
                : Math.Max(Now + 2f, backoff);
            int wantFailures = want.Outcome == BlacksiteAttemptOutcome.Failed ? prior + 1
                : want.Outcome == BlacksiteAttemptOutcome.Completed ? 0 : prior;
            string at = $"cause={cause}, prior failures={prior}";
            check(d.Outcome == want.Outcome,
                $"#1305 J2 PolicyTable: {at} closed {d.Outcome}, the table says {want.Outcome}");
            check(d.CloseCause == want.Close,
                $"#1305 J2 PolicyTable: {at} names close cause {d.CloseCause}, the table says {want.Close}");
            check(Unavailable(d) == want.Unavailable && (d.Stuck != BlacksiteCartStuckAnswer.None) == want.Unavailable
                    && (!want.Unavailable || d.Withdrawal == BlacksiteObjectiveWithdrawal.CartImmovable),
                $"#1305 J2 PolicyTable: {at} left the record {(Unavailable(d) ? "Unavailable" : "Available")} (stuck={d.Stuck}, withdrawal={d.Withdrawal}); no cause withdraws on a first release");
            check(float.IsNaN(wantRetry) ? float.IsNaN(d.RetryAt) : d.RetryAt == wantRetry,
                $"#1305 J2 PolicyTable: {at} retries the record and re-admits the holder at {d.RetryAt}, the table says {(float.IsNaN(wantRetry) ? "no retry" : wantRetry.ToString())}");
            check(history.Failures == wantFailures,
                $"#1305 J2 PolicyTable: {at} left failures={history.Failures}, the table's {want.Outcome} close leaves {wantFailures}");
        }
        Console.WriteLine("PASS #1305 J2 PolicyTable: all 10 release causes follow the table - PlanRefused/NoProgress/Separated Failed on max(now+2, backoff); Threat/Stunned/PlayerTook/HolderLost/ApproachRefused/PortalRefused Interrupted on now+2 (#1305 K2: a refused portal is waited out, never stuck); Delivered Completed, history cleared, retry on the 2 s floor (a ship device may still hold the cart); RetryAt is the holder's only re-admission time.");
    }

    // Row 2: the former cart stuck verdict, now the record's attempt memory. Two motor (Physical) refusals within the
    // cart's half extent on one leg latch it; inside the facility the second release writes the record off and
    // charges nothing. #1305 K2: the leg is the cart's world (R30), so the same pose on the other leg re-arms, and a
    // route refusal (blocker None) is no motor refusal: it is charged but never arms.
    private static void SamePoseLatchWritesOff(Action<bool, string> check)
    {
        var history = new BlacksiteObjectiveAttempts();
        var first = Release(BlacksiteReleaseCause.PlanRefused, history, Now, false, PayloadCartBlockerKind.Physical, 11.7f, 0f, -70.9f);
        check(!Unavailable(first) && first.Stuck == BlacksiteCartStuckAnswer.None && first.Outcome == BlacksiteAttemptOutcome.Failed
                && history.StuckToken == "armed" && history.Failures == 1,
            $"#1305 J2 SamePoseLatch: the first Physical plan refusal must only arm (stuck={first.Stuck}, token={history.StuckToken}, withdrawal={first.Withdrawal}, failures={history.Failures})");
        var second = Release(BlacksiteReleaseCause.PlanRefused, history, Now + 3f, false, PayloadCartBlockerKind.Physical, 11.9f, 0f, -71.2f); // 0.36 m away
        check(Unavailable(second) && second.Withdrawal == BlacksiteObjectiveWithdrawal.CartImmovable
                && second.Stuck == BlacksiteCartStuckAnswer.WriteOff && history.Stuck,
            $"#1305 J2 SamePoseLatch: the second Physical refusal 0.36 m from the first did not write the inside cart off (stuck={second.Stuck}, withdrawal={second.Withdrawal}, token={history.StuckToken})");
        check(second.Outcome == BlacksiteAttemptOutcome.Interrupted && history.Failures == 1 && float.IsNaN(second.RetryAt),
            $"#1305 J2 SamePoseLatch: the latching release charged the squad (outcome={second.Outcome}, failures={history.Failures}, retry={second.RetryAt}); a stuck answer is terminal and free");
        var later = Release(BlacksiteReleaseCause.PlanRefused, history, Now + 6f, true, PayloadCartBlockerKind.None, 40f, 0f, 40f);
        check(history.Stuck && Unavailable(later),
            "#1305 J2 SamePoseLatch: a later proven release from another pose cleared the latch; it must hold for the record's life");
        var moved = new BlacksiteObjectiveAttempts();
        Release(BlacksiteReleaseCause.PlanRefused, moved, Now, false, PayloadCartBlockerKind.Physical, 11.7f, 0f, -70.9f);
        var away = Release(BlacksiteReleaseCause.PlanRefused, moved, Now + 3f, false, PayloadCartBlockerKind.Physical, 11.7f + SamePose + .1f, 0f, -70.9f);
        check(!Unavailable(away) && away.Stuck == BlacksiteCartStuckAnswer.None && away.Outcome == BlacksiteAttemptOutcome.Failed
                && moved.StuckToken == "armed" && moved.Failures == 2,
            $"#1305 J2 SamePoseLatch: a second refusal {SamePose + .1f:0.0} m away latched instead of re-arming (stuck={away.Stuck}, withdrawal={away.Withdrawal}, token={moved.StuckToken})");
        var legs = new BlacksiteObjectiveAttempts();
        Release(BlacksiteReleaseCause.NoProgress, legs, Now, false, PayloadCartBlockerKind.Physical, 11.7f, 0f, -70.9f, outside: false);
        var otherLeg = Release(BlacksiteReleaseCause.NoProgress, legs, Now + 3f, false, PayloadCartBlockerKind.Physical, 11.7f, 0f, -70.9f, outside: true);
        check(!legs.Stuck && legs.StuckToken == "armed" && otherLeg.Stuck == BlacksiteCartStuckAnswer.None && !Unavailable(otherLeg)
                && otherLeg.Outcome == BlacksiteAttemptOutcome.Failed && legs.Failures == 2,
            $"#1305 K2 SamePoseLatch: a second Physical refusal at the same pose on the other leg latched instead of re-arming (stuck={otherLeg.Stuck}, token={legs.StuckToken}, withdrawal={otherLeg.Withdrawal}, failures={legs.Failures})");
        var path = new BlacksiteObjectiveAttempts();
        var pathFirst = Release(BlacksiteReleaseCause.PlanRefused, path, Now, false, PayloadCartBlockerKind.None, 11.7f, 0f, -70.9f);
        check(path.StuckToken == "none" && pathFirst.Outcome == BlacksiteAttemptOutcome.Failed && path.Failures == 1,
            $"#1305 K2 SamePoseLatch: a route refusal (blocker None) armed the memory or was not charged (token={path.StuckToken}, outcome={pathFirst.Outcome}, failures={path.Failures})");
        var pathSecond = Release(BlacksiteReleaseCause.PlanRefused, path, Now + 3f, false, PayloadCartBlockerKind.None, 11.7f, 0f, -70.9f);
        check(path.StuckToken == "none" && pathSecond.Stuck == BlacksiteCartStuckAnswer.None && !Unavailable(pathSecond)
                && pathSecond.Outcome == BlacksiteAttemptOutcome.Failed && path.Failures == 2,
            $"#1305 K2 SamePoseLatch: two route refusals (blocker None) at one pose must stay charged and Available, never latched (token={path.StuckToken}, stuck={pathSecond.Stuck}, withdrawal={pathSecond.Withdrawal}, outcome={pathSecond.Outcome}, failures={path.Failures})");
        Console.WriteLine("PASS #1305 J2/K2 SamePoseLatch: the first Physical PlanRefused arms and stays Available; the second within the cart's half extent on the same leg writes the inside cart off (CartImmovable, Interrupted, no failure, no retry) and the latch survives a later proof; one beyond it, or at the same pose on the other leg, re-arms and stays Available; two route refusals (blocker None) at one pose never arm and are charged Failed.");
    }

    // Row 3: a NoProgress holder is re-admitted on the record retry. The cart proves its route on a Carried release
    // (Release passes the cart's ReleaseNpcPusherServer proof and blocker to DecideRelease), and a proof disarms the
    // memory, so the next motor refusal at the same pose re-arms and is an ordinary charged release.
    private static void ProofReadmitsWithoutBench(Action<bool, string> check)
    {
        const float X = 5f, Y = 0f, Z = 5f;
        var history = new BlacksiteObjectiveAttempts();
        var stalled = Release(BlacksiteReleaseCause.NoProgress, history, 100f, false, PayloadCartBlockerKind.Physical, X, Y, Z);
        check(!Unavailable(stalled) && stalled.RetryAt == 102f && history.StuckToken == "armed",
            $"#1305 J2 NoProgressReadmit: the first Physical stall at t=100 must arm, stay Available and retry at 102 (retry={stalled.RetryAt}, withdrawal={stalled.Withdrawal}, token={history.StuckToken})");
        var proved = Release(BlacksiteReleaseCause.NoProgress, history, 104f, true, PayloadCartBlockerKind.None, X, Y, Z);
        check(!Unavailable(proved) && history.StuckToken == "none",
            $"#1305 J2 NoProgressReadmit: a release whose cart route proved did not disarm the memory (token={history.StuckToken}, withdrawal={proved.Withdrawal})");
        const float T = 110f;
        var again = Release(BlacksiteReleaseCause.NoProgress, history, T, false, PayloadCartBlockerKind.Physical, X, Y, Z);
        check(!Unavailable(again) && again.Stuck == BlacksiteCartStuckAnswer.None && history.StuckToken == "armed",
            $"#1305 J2 NoProgressReadmit: the Physical stall after a proof latched at the same pose (stuck={again.Stuck}, withdrawal={again.Withdrawal}, token={history.StuckToken})");
        float readmitAt = Math.Max(T + 2f, T + 6f); // failure 3 of 6: the attempt backoff is 6 s
        check(history.Failures == 3 && again.RetryAt == readmitAt,
            $"#1305 J2 NoProgressReadmit: the holder is re-admitted at {again.RetryAt} (failures={history.Failures}), not max(t+2, backoff)={readmitAt}; nothing may bench him longer (the old bench was 30 s)");
        Console.WriteLine("PASS #1305 J2 NoProgressReadmit: a Physical NoProgress stall arms and retries at t+2; a proving release disarms the memory, so the next Physical stall at the same pose re-arms, stays Available and re-admits record and holder at max(t+2, attempt backoff), never on a 30 s bench.");
    }

    // Row 4 (#1305 K2, R31): a door is no motor refusal. A carried holder's PlanRefused then NoProgress refusal at a
    // door leaf, 0.2 m apart, is waited out: Interrupted, retried on the 2 s floor whatever the backoff, no failure
    // charged, the memory never armed. A refused portal (sealed by a lockdown, blocker Door, or not, None) is too.
    private static void DoorWaits(Action<bool, string> check)
    {
        foreach (int prior in new[] { 0, 3 })
        {
            var history = WithFailures(prior);
            float t = Now;
            float x = 11.7f;
            foreach (var cause in new[] { BlacksiteReleaseCause.PlanRefused, BlacksiteReleaseCause.NoProgress })
            {
                var d = Release(cause, history, t, false, PayloadCartBlockerKind.Door, x, 0f, -70.9f);
                string at = $"cause={cause}, prior failures={prior}, t={t}";
                check(history.StuckToken == "none" && d.Stuck == BlacksiteCartStuckAnswer.None && !Unavailable(d),
                    $"#1305 K2 DoorWaits: {at}: a Door refusal fed the stuck memory (token={history.StuckToken}, stuck={d.Stuck}, withdrawal={d.Withdrawal}); only the motor's Physical refusal may");
                check(d.Outcome == BlacksiteAttemptOutcome.Interrupted && d.CloseCause == BlacksiteObjectiveCloseCause.Interrupted
                        && d.RetryAt == t + 2f && history.Failures == prior,
                    $"#1305 K2 DoorWaits: {at}: a Door refusal was charged (outcome={d.Outcome}, close={d.CloseCause}, retry={d.RetryAt}, failures={history.Failures}); it must wait on the 2 s floor");
                t += 3f;
                x += .2f;
            }
        }
        foreach (var blocker in new[] { PayloadCartBlockerKind.Door, PayloadCartBlockerKind.None })
        foreach (bool outside in new[] { false, true })
        {
            var history = WithFailures(1);
            for (int i = 0; i < 2; i++)
            {
                float t = Now + 3f * i;
                var d = Release(BlacksiteReleaseCause.PortalRefused, history, t, null, blocker, 0f, 0f, 0f, outside);
                string at = $"PortalRefused blocker={blocker}, outside={outside}, release {i + 1}";
                check(history.StuckToken == "none" && d.Stuck == BlacksiteCartStuckAnswer.None && !Unavailable(d)
                        && d.Outcome == BlacksiteAttemptOutcome.Interrupted && d.CloseCause == BlacksiteObjectiveCloseCause.Interrupted
                        && d.RetryAt == t + 2f && history.Failures == 1,
                    $"#1305 K2 DoorWaits: {at} was not waited out (token={history.StuckToken}, stuck={d.Stuck}, withdrawal={d.Withdrawal}, outcome={d.Outcome}, close={d.CloseCause}, retry={d.RetryAt}, failures={history.Failures})");
            }
        }
        Console.WriteLine("PASS #1305 K2 DoorWaits: a carried holder's Door refusals (PlanRefused, then NoProgress 0.2 m on) never arm or latch, close Interrupted, retry on now+2 with 0 or 3 prior failures and charge nothing; a refused portal (blocker Door or None, inside or outside) is waited out the same way, never latched.");
    }

    // Row 5 (#1305 K2, R30/R31): a goal in the other world is no motor refusal; the haul waits for its leg.
    private static void WrongLegWaits(Action<bool, string> check)
    {
        var history = new BlacksiteObjectiveAttempts();
        float t = Now;
        foreach (var cause in new[] { BlacksiteReleaseCause.PlanRefused, BlacksiteReleaseCause.NoProgress })
        {
            var d = Release(cause, history, t, false, PayloadCartBlockerKind.WrongLeg, 11.7f, 0f, -70.9f);
            string at = $"cause={cause}, t={t}";
            check(history.StuckToken == "none" && d.Stuck == BlacksiteCartStuckAnswer.None && !Unavailable(d),
                $"#1305 K2 WrongLegWaits: {at}: a WrongLeg refusal fed the stuck memory (token={history.StuckToken}, stuck={d.Stuck}, withdrawal={d.Withdrawal}); only the motor's Physical refusal may");
            check(d.Outcome == BlacksiteAttemptOutcome.Interrupted && d.RetryAt == t + 2f && history.Failures == 0,
                $"#1305 K2 WrongLegWaits: {at}: a WrongLeg refusal was charged (outcome={d.Outcome}, retry={d.RetryAt}, failures={history.Failures}); it must wait on the 2 s floor");
            t += 3f;
        }
        Console.WriteLine("PASS #1305 K2 WrongLegWaits: two WrongLeg refusals at one pose never arm or latch, close Interrupted, retry on now+2, charge nothing and leave the record Available.");
    }

    // Row 6 (#1305 K2, R31): a Reserved holder never had the cart's handle, so whatever its release carries it never
    // writes the cart's stuck memory, neither arming it nor disarming one a carried motor refusal armed.
    private static void ReservedNeverWritesCart(Action<bool, string> check)
    {
        foreach (var cause in new[] { BlacksiteReleaseCause.NoProgress, BlacksiteReleaseCause.ApproachRefused })
        {
            var history = new BlacksiteObjectiveAttempts();
            for (int i = 0; i < 2; i++)
            {
                var d = Release(cause, history, Now + 3f * i, false, PayloadCartBlockerKind.Physical, 11.7f, 0f, -70.9f, reserved: true);
                check(history.StuckToken == "none" && d.Stuck == BlacksiteCartStuckAnswer.None && !Unavailable(d),
                    $"#1305 K2 ReservedNeverWritesCart: Reserved {cause} release {i + 1} with an unproved route and a Physical blocker wrote the cart's stuck memory (token={history.StuckToken}, stuck={d.Stuck}, withdrawal={d.Withdrawal})");
            }
        }
        var armed = new BlacksiteObjectiveAttempts();
        Release(BlacksiteReleaseCause.NoProgress, armed, Now, false, PayloadCartBlockerKind.Physical, 11.7f, 0f, -70.9f);
        check(armed.StuckToken == "armed",
            $"#1305 K2 ReservedNeverWritesCart: the carried Physical refusal that seeds this row did not arm (token={armed.StuckToken})");
        Release(BlacksiteReleaseCause.NoProgress, armed, Now + 3f, true, PayloadCartBlockerKind.None, 11.7f, 0f, -70.9f, reserved: true);
        check(armed.StuckToken == "armed",
            $"#1305 K2 ReservedNeverWritesCart: a Reserved release with a proven route disarmed the memory a carried motor refusal armed (token={armed.StuckToken})");
        Console.WriteLine("PASS #1305 K2 ReservedNeverWritesCart: Reserved NoProgress and ApproachRefused releases with an unproved route and a Physical blocker, twice at one pose, leave the memory none and the record Available; a Reserved proven release leaves an armed memory armed.");
    }
}
