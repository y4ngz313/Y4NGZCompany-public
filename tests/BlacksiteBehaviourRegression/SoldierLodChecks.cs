using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1433 S4: the per-soldier presentation LOD (BlacksiteSoldierLodPolicy). Every row drives the production
// Step/Budget/ForServerAuthority with explicit distances, visibility, clock and frame numbers, the way one
// soldier's Update would on one peer. What is pinned is the tier rule with its hysteresis and unseen clock,
// the Mid stagger, the Far budget seen and unseen, the snap on leaving Far only, and that the host tick never
// waits for a tier.
static class SoldierLodChecks
{
    const float Dt = 1f / 60f;

    internal static void Run(Action<bool, string> check)
    {
        TierRow(check);
        HysteresisRow(check);
        FarBudgetRow(check);
        ResumeRow(check);
        HostRow(check);
        MidCadenceRow(check);
        Console.WriteLine("PASS #1433 S4: a soldier is Near inside 18 m whatever is seen, Far beyond 60 m or unseen for "
            + "0.5 s, Mid between, with 22 m and 52 m to leave; an unseen Far soldier beyond 40 m writes no animator and no aim pose, "
            + "a visible one or an unseen one within 40 m (footsteps) every 6 frames, and both refresh the helmet and equipment only every 30 and 10 frames; "
            + "leaving Far snaps on the same frame, a Near/Mid change presents everything damped; Mid presents every "
            + "other frame staggered by member; the host tick and the host's animator, aim and equipment never wait.");
    }

    // A fresh state stepped once at frame 1, time 0.
    static BlacksiteSoldierLodState Fresh(float distance, bool visible, out BlacksiteSoldierLodTier tier)
    {
        var s = new BlacksiteSoldierLodState();
        tier = BlacksiteSoldierLodPolicy.Step(ref s, distance, visible, 0f, 1);
        return s;
    }

    // (a) The tier from distance and visibility alone.
    static void TierRow(Action<bool, string> check)
    {
        Fresh(10f, true, out var near);
        check(near == BlacksiteSoldierLodTier.Near, $"[Lod] (a) a soldier 10 m from the camera is Near, saw {near}");
        Fresh(40f, true, out var mid);
        check(mid == BlacksiteSoldierLodTier.Mid, $"[Lod] (a) a seen soldier 40 m from the camera is Mid, saw {mid}");
        Fresh(100f, true, out var far);
        check(far == BlacksiteSoldierLodTier.Far, $"[Lod] (a) a seen soldier 100 m from the camera is Far, saw {far}");

        var unseen = Fresh(40f, false, out var unseenStart);
        var brief = BlacksiteSoldierLodPolicy.Step(ref unseen, 40f, false, .2f, 13);
        check(unseenStart == BlacksiteSoldierLodTier.Mid && brief == BlacksiteSoldierLodTier.Mid,
            $"[Lod] (a) a soldier 40 m away unseen for 0.2 s stays Mid (a glance away is not Far), saw {unseenStart} then {brief}");
        var longer = BlacksiteSoldierLodPolicy.Step(ref unseen, 40f, false, .6f, 37);
        check(longer == BlacksiteSoldierLodTier.Far, $"[Lod] (a) a soldier 40 m away unseen for 0.6 s is Far, saw {longer}");

        var behind = Fresh(10f, false, out _);
        var stillNear = BlacksiteSoldierLodPolicy.Step(ref behind, 10f, false, 5f, 301);
        check(stillNear == BlacksiteSoldierLodTier.Near,
            $"[Lod] (a) a soldier 10 m away unseen for 5 s is still Near: the Near band ignores visibility, saw {stillNear}");
    }

    // (b) Each band is left by the wider edge: Near 18 in / 22 out, Far 60 in / 52 out.
    static void HysteresisRow(Action<bool, string> check)
    {
        var s = Fresh(18f, true, out var start);
        check(start == BlacksiteSoldierLodTier.Near, $"[Lod] (b) 18 m is inside the Near band, saw {start}");
        var walk = new List<string>();
        float time = 0f; int frame = 1;
        foreach (float d in new[] { 20f, 23f, 21f, 17f })
            walk.Add(d + "=" + BlacksiteSoldierLodPolicy.Step(ref s, d, true, time += Dt, ++frame));
        check(string.Join(",", walk) == "20=Near,23=Mid,21=Mid,17=Near",
            $"[Lod] (b) Near holds to 22 m and is re-entered only inside 18 m: expected 20=Near,23=Mid,21=Mid,17=Near, saw {string.Join(",", walk)}");

        var m = Fresh(40f, true, out var midStart);
        check(midStart == BlacksiteSoldierLodTier.Mid, $"[Lod] (b) 40 m is Mid, saw {midStart}");
        walk.Clear(); time = 0f; frame = 1;
        foreach (float d in new[] { 61f, 55f, 50f })
            walk.Add(d + "=" + BlacksiteSoldierLodPolicy.Step(ref m, d, true, time += Dt, ++frame));
        check(string.Join(",", walk) == "61=Far,55=Far,50=Mid",
            $"[Lod] (b) Far is entered beyond 60 m and held to 52 m: expected 61=Far,55=Far,50=Mid, saw {string.Join(",", walk)}");
    }

    // (c) 120 frames in Far after the entry frame: unseen beyond FarAudibleMetres, no animator writes and no
    // aim pose, and only a trickle of helmet and equipment refreshes - but never none; still rendered, or
    // unseen but within earshot, the animator and the aim pose every sixth frame so a distant visible squad
    // never freezes and an audible one behind a wall keeps its locomotion clips' footstep events.
    static void FarBudgetRow(Action<bool, string> check)
    {
        var s = Fresh(100f, false, out _);
        int writes = 0, aim = 0, helmet = 0, equipment = 0, snaps = 0;
        for (int frame = 2; frame <= 121; frame++)
        {
            BlacksiteSoldierLodPolicy.Step(ref s, 100f, false, frame * Dt, frame);
            var budget = BlacksiteSoldierLodPolicy.Budget(in s, frame, 3);
            if (budget.AnimatorWrites) writes++;
            if (budget.AimPose) aim++;
            if (budget.HelmetPose) helmet++;
            if (budget.Equipment) equipment++;
            if (budget.Snap) snaps++;
        }
        check(writes == 0 && aim == 0 && snaps == 0,
            $"[Lod] (c) an unseen Far soldier writes no animator parameter and drives no aim pose: animatorWrites={writes}, aimPose={aim}, snaps={snaps} over 120 frames");
        check(helmet >= 1 && helmet <= 5,
            $"[Lod] (c) Far refreshes the helmet light pose once per 30 frames (1..5 in 120), saw {helmet}");
        check(equipment >= 1 && equipment <= 13,
            $"[Lod] (c) Far refreshes the equipment once per 10 frames (1..13 in 120), saw {equipment}");

        var seen = Fresh(100f, true, out _);
        int seenWrites = 0, seenAim = 0, seenSnaps = 0;
        for (int frame = 2; frame <= 121; frame++)
        {
            BlacksiteSoldierLodPolicy.Step(ref seen, 100f, true, frame * Dt, frame);
            var budget = BlacksiteSoldierLodPolicy.Budget(in seen, frame, 3);
            if (budget.AnimatorWrites) seenWrites++;
            if (budget.AimPose) seenAim++;
            if (budget.Snap) seenSnaps++;
        }
        check(seenWrites == 20 && seenAim == 20 && seenSnaps == 0,
            $"[Lod] (c) a visible Far soldier writes the animator and drives the aim pose every 6th frame, damped: expected 20 and 20 of 120, saw animatorWrites={seenWrites}, aimPose={seenAim}, snaps={seenSnaps}");

        var heard = Fresh(30f, false, out _);
        var heardTier = BlacksiteSoldierLodPolicy.Step(ref heard, 30f, false, .6f, 37);
        int heardWrites = 0, heardAim = 0;
        for (int frame = 38; frame <= 157; frame++)
        {
            BlacksiteSoldierLodPolicy.Step(ref heard, 30f, false, .6f + (frame - 37) * Dt, frame);
            var budget = BlacksiteSoldierLodPolicy.Budget(in heard, frame, 3);
            if (budget.AnimatorWrites) heardWrites++;
            if (budget.AimPose) heardAim++;
        }
        check(heardTier == BlacksiteSoldierLodTier.Far && heardWrites == 20 && heardAim == 20,
            $"[Lod] (c) an unseen Far soldier 30 m away is audible: it writes the animator and drives the aim pose every 6th frame so its footstep events keep cadence: expected Far, 20 and 20 of 120, saw {heardTier}, animatorWrites={heardWrites}, aimPose={heardAim}");
    }

    // (d) Leaving Far is immediate, and the frame it happens on presents everything, snapped. A Near/Mid
    // change presents everything too, but damped: both tiers were presented recently enough to blend.
    static void ResumeRow(Action<bool, string> check)
    {
        var s = Fresh(100f, true, out _);
        for (int frame = 2; frame <= 30; frame++) BlacksiteSoldierLodPolicy.Step(ref s, 100f, true, frame * Dt, frame);
        var tier = BlacksiteSoldierLodPolicy.Step(ref s, 5f, true, 31 * Dt, 31);
        var budget = BlacksiteSoldierLodPolicy.Budget(in s, 31, 0);
        check(tier == BlacksiteSoldierLodTier.Near, $"[Lod] (d) a Far soldier stepped to 5 m is Near on that Step, saw {tier}");
        check(budget.AnimatorWrites && budget.Snap && budget.AimPose && budget.HelmetPose && budget.Equipment,
            $"[Lod] (d) the resume frame presents everything snapped to the authoritative pose: animatorWrites={budget.AnimatorWrites}, "
            + $"snap={budget.Snap}, aim={budget.AimPose}, helmet={budget.HelmetPose}, equipment={budget.Equipment}");
        var next = BlacksiteSoldierLodPolicy.Budget(in s, 32, 0);
        check(next.AnimatorWrites && !next.Snap, "[Lod] (d) the frame after the resume damps as usual (no second snap)");

        var hidden = Fresh(40f, false, out _);
        BlacksiteSoldierLodPolicy.Step(ref hidden, 40f, false, .6f, 37);
        var seen = BlacksiteSoldierLodPolicy.Step(ref hidden, 40f, true, .62f, 38);
        var seenBudget = BlacksiteSoldierLodPolicy.Budget(in hidden, 38, 0);
        check(seen == BlacksiteSoldierLodTier.Mid && seenBudget.AnimatorWrites && seenBudget.Snap,
            $"[Lod] (d) an unseen Far soldier at 40 m seen again is Mid on that Step and snaps, saw {seen}, snap={seenBudget.Snap}");

        var walker = Fresh(10f, true, out _);
        var toMid = BlacksiteSoldierLodPolicy.Step(ref walker, 30f, true, Dt, 2);
        var toMidBudget = BlacksiteSoldierLodPolicy.Budget(in walker, 2, 1);
        check(toMid == BlacksiteSoldierLodTier.Mid && toMidBudget.AnimatorWrites && toMidBudget.AimPose && !toMidBudget.Snap,
            $"[Lod] (d) a Near soldier stepped to 30 m is Mid and its change frame presents everything without a snap, saw {toMid}, "
            + $"animatorWrites={toMidBudget.AnimatorWrites}, aim={toMidBudget.AimPose}, snap={toMidBudget.Snap}");
        var backNear = BlacksiteSoldierLodPolicy.Step(ref walker, 10f, true, 2 * Dt, 3);
        var backNearBudget = BlacksiteSoldierLodPolicy.Budget(in walker, 3, 1);
        check(backNear == BlacksiteSoldierLodTier.Near && backNearBudget.AnimatorWrites && !backNearBudget.Snap,
            $"[Lod] (d) a Mid soldier stepped back to 10 m is Near and its change frame does not snap, saw {backNear}, snap={backNearBudget.Snap}");
    }

    // (e) The host tick never waits for a tier, and on the server-authority peer the animator, the aim pose
    // and the equipment (which the host's fire gate, baton window and baton phase read) run every frame,
    // damped; only the helmet light pose keeps the tier's cadence.
    static void HostRow(Action<bool, string> check)
    {
        foreach (float distance in new[] { 5f, 40f, 100f })
        {
            var s = Fresh(distance, true, out var tier);
            int ticks = 0, hostFull = 0, helmetKept = 0;
            for (int frame = 2; frame <= 121; frame++)
            {
                BlacksiteSoldierLodPolicy.Step(ref s, distance, true, frame * Dt, frame);
                var budget = BlacksiteSoldierLodPolicy.Budget(in s, frame, 2);
                var host = BlacksiteSoldierLodPolicy.ForServerAuthority(in budget);
                if (budget.HostAuthorityTick && host.HostAuthorityTick) ticks++;
                if (host.AnimatorWrites && host.AimPose && host.Equipment && !host.Snap) hostFull++;
                if (host.HelmetPose == budget.HelmetPose) helmetKept++;
            }
            check(ticks == 120, $"[Lod] (e) {tier}: the host authority tick runs on every one of 120 frames, saw {ticks}");
            check(hostFull == 120,
                $"[Lod] (e) {tier}: the server-authority peer writes the animator, drives the aim pose and the equipment every frame, never snapped, saw {hostFull}/120");
            check(helmetKept == 120, $"[Lod] (e) {tier}: the server-authority peer keeps the tier's helmet cadence, saw {helmetKept}/120");
        }
        var entry = BlacksiteSoldierLodPolicy.ForServerAuthority(BlacksiteSoldierLodPolicy.Budget(new BlacksiteSoldierLodState(), 1, 0));
        check(entry.HostAuthorityTick && entry.AnimatorWrites && !entry.Snap,
            "[Lod] (e) the server-authority peer never snaps, not even on a tier change: its blend is the host's fire gate input");
    }

    // (f) Mid presents every other frame, and two members a phase apart present on alternate frames.
    static void MidCadenceRow(Action<bool, string> check)
    {
        var even = Fresh(40f, true, out _);
        var odd = Fresh(40f, true, out _);
        var evenFrames = new HashSet<int>();
        var oddFrames = new HashSet<int>();
        int evenAim = 0, evenEquipment = 0;
        for (int frame = 2; frame <= 61; frame++)
        {
            BlacksiteSoldierLodPolicy.Step(ref even, 40f, true, frame * Dt, frame);
            BlacksiteSoldierLodPolicy.Step(ref odd, 40f, true, frame * Dt, frame);
            var a = BlacksiteSoldierLodPolicy.Budget(in even, frame, 0);
            var b = BlacksiteSoldierLodPolicy.Budget(in odd, frame, 1);
            if (a.AnimatorWrites) evenFrames.Add(frame);
            if (b.AnimatorWrites) oddFrames.Add(frame);
            if (a.AimPose) evenAim++;
            if (a.Equipment) evenEquipment++;
        }
        check(evenFrames.Count == 30 && oddFrames.Count == 30,
            $"[Lod] (f) Mid writes the animator on every other frame: 30 of 60, saw phase 0 {evenFrames.Count}, phase 1 {oddFrames.Count}");
        check(evenAim == 30 && evenEquipment == 30,
            $"[Lod] (f) Mid drives the aim pose and the equipment on the same cadence: aim {evenAim}, equipment {evenEquipment} of 60");
        check(!evenFrames.Overlaps(oddFrames),
            "[Lod] (f) members one phase apart present on different frames, so a squad spreads its Mid work");
    }
}
