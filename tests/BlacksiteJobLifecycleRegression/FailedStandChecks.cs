using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1788 W2-S2: Dune salvage 317 reused one failed stand five times; drive the round's history
// through release and first-admissible candidate selection without duplicating its distance rule.
static class FailedStandChecks
{
    internal static void Run(Action<bool, string> check)
    {
        FailedStandRotation(check);
        FailedStandBoundary(check);
        FailedStandBound(check);
    }

    private static void FailedStandRotation(Action<bool, string> check)
    {
        var history = new BlacksiteObjectiveAttempts();
        (float X, float Y, float Z)[] candidates = { (0f, 0f, .8f), (.3f, 0f, .75f), (.8f, 0f, 0f), (0f, 0f, -.8f) };
        (float X, float Y, float Z) Select()
        {
            foreach (var point in candidates)
                if (!history.IsFailedStand(point.X, point.Y, point.Z, .5f)) return point;
            throw new Exception("#1788 W2-S2 FailedStandRotation: no candidate admitted");
        }

        var first = Select();
        check(first == candidates[0], "#1788 W2-S2 FailedStandRotation: the first attempt must pick P0");
        history.Close(BlacksiteAttemptOutcome.Failed);
        history.NoteFailedStand(first.X, first.Y, first.Z);
        var second = Select();
        check(second == candidates[2] && second != first && !history.IsFailedStand(second.X, second.Y, second.Z, .5f),
            "#1788 W2-S2 FailedStandRotation: release 1 must skip failed P0 and nearby P1 to pick P2");
        history.Close(BlacksiteAttemptOutcome.Failed);
        history.NoteFailedStand(second.X, second.Y, second.Z);
        var third = Select();
        check(third == candidates[3] && third != first && third != second
                && !history.IsFailedStand(third.X, third.Y, third.Z, .5f),
            "#1788 W2-S2 FailedStandRotation: release 2 must pick P3, distinct from both failed stands");
        check(history.Failures == 2 && history.FailedStands == 2
                && history.IsFailedStand(first.X, first.Y, first.Z, .5f)
                && history.IsFailedStand(second.X, second.Y, second.Z, .5f),
            "#1788 W2-S2 FailedStandRotation: two failed releases must retain both failures and both stands");
        Console.WriteLine("PASS #1788 W2-S2 FailedStandRotation: two failed releases rotate P0 to P2 to P3, skipping every noted stand and P1 within 0.5 m of P0.");
    }

    private static void FailedStandBoundary(Action<bool, string> check)
    {
        var history = new BlacksiteObjectiveAttempts();
        check(history.FailedStands == 0 && !history.IsFailedStand(0f, 0f, 0f, .5f),
            "#1788 W2-S2 FailedStandBoundary: a new objective has no failed stands");
        history.Close(BlacksiteAttemptOutcome.Failed);
        history.NoteFailedStand(0f, 0f, 0f);
        foreach (var point in new[] { (.5f, 0f, 0f), (0f, .5f, 0f), (0f, 0f, .5f) })
            check(!history.IsFailedStand(point.Item1, point.Item2, point.Item3, .5f),
                "#1788 W2-S2 FailedStandBoundary: exactly 0.5 m is admitted on every axis");
        foreach (var point in new[] { (.49f, 0f, 0f), (0f, .49f, 0f), (0f, 0f, .49f) })
            check(history.IsFailedStand(point.Item1, point.Item2, point.Item3, .5f),
                "#1788 W2-S2 FailedStandBoundary: 0.49 m is refused on every axis");
        check(history.IsFailedStand(.25f, .25f, .25f, .5f) && !history.IsFailedStand(.375f, .375f, 0f, .5f),
            "#1788 W2-S2 FailedStandBoundary: the exclusion is a 3D distance, not an axis-aligned box or axis sum");
        history.Close(BlacksiteAttemptOutcome.Interrupted);
        check(history.Failures == 1 && history.FailedStands == 1 && history.IsFailedStand(0f, 0f, 0f, .5f),
            "#1788 W2-S2 FailedStandBoundary: an interrupted close changes neither failures nor failed stands");
        history.NoteFailedStand(2f, 0f, 0f);
        check(history.Failures == 1 && history.FailedStands == 2 && history.IsFailedStand(2f, 0f, 0f, .5f),
            "#1788 W2-S2 FailedStandBoundary: explicitly noting a stand changes only the stand history");
        history.Close(BlacksiteAttemptOutcome.Completed);
        check(history.Failures == 1 && history.FailedStands == 2
                && history.IsFailedStand(0f, 0f, 0f, .5f) && history.IsFailedStand(2f, 0f, 0f, .5f),
            "#1788 W2-S2 FailedStandBoundary: a completed close preserves the failed stands too");
        history.CreditHaulProgress();
        check(history.Failures == 0 && history.FailedStands == 2
                && history.IsFailedStand(0f, 0f, 0f, .5f) && history.IsFailedStand(2f, 0f, 0f, .5f),
            "#1788 W2-S2 FailedStandBoundary: haul progress clears failures but never the round's failed stands");
        Console.WriteLine("PASS #1788 W2-S2 FailedStandBoundary: the 3D exclusion is strictly below 0.5 m, interrupted closes preserve both histories, and haul credit clears failures but retains failed stands.");
    }

    private static void FailedStandBound(Action<bool, string> check)
    {
        var history = new BlacksiteObjectiveAttempts();
        for (int i = 0; i <= BlacksiteObjectiveAttempts.MaxFailures; i++)
        {
            history.NoteFailedStand(i * 2f, 0f, 0f);
            check(history.FailedStands == Math.Min(i + 1, BlacksiteObjectiveAttempts.MaxFailures),
                $"#1788 W2-S2 FailedStandBound: noting stand {i} must retain at most MaxFailures stands");
        }
        check(history.FailedStands == BlacksiteObjectiveAttempts.MaxFailures && !history.IsFailedStand(0f, 0f, 0f, .5f),
            "#1788 W2-S2 FailedStandBound: the seventh stand must evict the oldest and keep the count capped");
        for (int i = 1; i <= BlacksiteObjectiveAttempts.MaxFailures; i++)
            check(history.IsFailedStand(i * 2f, 0f, 0f, .5f),
                $"#1788 W2-S2 FailedStandBound: retained stand {i}, including the newest, must still be refused");
        Console.WriteLine("PASS #1788 W2-S2 FailedStandBound: noting MaxFailures plus one distinct stands retains MaxFailures, evicts the oldest, and still refuses every retained stand including the newest.");
    }
}
