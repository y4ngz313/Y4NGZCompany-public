using System;
using Y4NGZCompany.Escalations.Bundy;
using static Checks;

// #1746 SP7 (Q1a): the finisher kill stops the victim's presentation, which restores the standing
// pose, before KillPlayer; the corpse copied that pose and snapped upright. The kill now captures
// the clip pose first, and each new corpse asks the policy whether it starts in that capture: only
// its own player's, fresh, unused, and near its root.
static class FinisherDeathPoseRows
{
    const int Victim = 2;
    const double CapturedAt = 0; // so `now - CapturedAt` is exactly the age under test, for any MaxAgeSeconds
    const float Near = 1.8f; // NeckSlash/SawMiddle kill poses: the pelvis 1.7-1.9 m from the victim's root

    static void Same<T>(T value, T expected, string label)
    {
        if (!Equals(value, expected)) throw new Exception(label + ": " + value + " != " + expected);
        Passed++;
    }

    internal static void Run()
    {
        Freshness();
        Ownership();
        Distance();
    }

    // A capture of Victim at CapturedAt, asked about a corpse `age` seconds later.
    static BundyFinisherDeathPoseResult Decide(double age, int corpse = Victim, bool consumed = false, float distance = Near)
    {
        return BundyFinisherDeathPosePolicy.Decide(true, Victim, CapturedAt, consumed, corpse, CapturedAt + age, distance);
    }

    static void Freshness()
    {
        double maxAge = BundyFinisherDeathPosePolicy.MaxAgeSeconds;

        Same(Decide(0), BundyFinisherDeathPoseResult.Apply,
            "the owner's corpse, spawned inline in KillPlayer the frame of the capture, starts in the kill pose");
        Same(Decide(0.3), BundyFinisherDeathPoseResult.Apply,
            "a non-owner's corpse one KillPlayer round trip later starts in it too");
        Same(Decide(maxAge), BundyFinisherDeathPoseResult.Apply,
            "a pose exactly MaxAgeSeconds old still applies");
        Same(Decide(maxAge + 0.001), BundyFinisherDeathPoseResult.Stale,
            "a pose just past MaxAgeSeconds is stale");
        Same(Decide(1.5), BundyFinisherDeathPoseResult.Stale,
            "the server's unconfirmed-kill retry 1.5 s after the kill never reuses the kill-time pose");
        Same(Decide(-0.01), BundyFinisherDeathPoseResult.Stale,
            "a capture the clock places after its corpse is not trusted");
    }

    static void Ownership()
    {
        Same(Decide(0.1, corpse: Victim + 1), BundyFinisherDeathPoseResult.OtherPlayer,
            "another player's corpse never takes this victim's pose");
        Same(Decide(0.1, consumed: true), BundyFinisherDeathPoseResult.Consumed,
            "a second corpse of the same player never reuses a pose an earlier corpse took");
        Same(BundyFinisherDeathPosePolicy.Decide(false, -1, 0, false, Victim, CapturedAt, 0f), BundyFinisherDeathPoseResult.NoStash,
            "with nothing captured (round cleared, or no victim animation started) the corpse keeps vanilla's copy");
    }

    static void Distance()
    {
        float max = BundyFinisherDeathPosePolicy.MaxPartDistance;

        Same(Decide(0.1, distance: 3.5f), BundyFinisherDeathPoseResult.Apply,
            "StabLift's lifted kill pose (pelvis about 3.1 m, neck about 3.2 m from the root, the head above) still applies");
        Same(Decide(0.1, distance: max), BundyFinisherDeathPoseResult.Apply,
            "a part exactly MaxPartDistance from the corpse's root still applies");
        Same(Decide(0.1, distance: max + 0.01f), BundyFinisherDeathPoseResult.TooFar,
            "a part beyond MaxPartDistance means the root moved since the capture: vanilla's copy instead");
        Same(Decide(0.1, distance: float.PositiveInfinity), BundyFinisherDeathPoseResult.TooFar,
            "a corpse with no player root to measure against is too far");
        Same(Decide(0.1, distance: float.NaN), BundyFinisherDeathPoseResult.TooFar,
            "a corrupt distance is too far, never applied");
    }
}
