using UnityEngine;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1293 R1: the squad's ONE world model, driven through the production table. Every lifetime row
// names the deleted per-store constant BlacksiteWorldModel.MemorySeconds replaced, at a time the
// deleted constant answers differently, so each row fails against the store it replaced.
static class WorldModelChecks
{
    private const ulong Player = 101UL, Crawler = 202UL, Witness = 303UL, Member = 9001UL, Teammate = 9002UL;
    private const int Slot = 2, OtherSlot = 5;
    private static readonly Vector3 Here = new Vector3(10f, 0f, 10f);
    private static readonly Vector3 Elsewhere = new Vector3(40f, 0f, 40f);

    internal static void Run(Action<bool, string> check)
    {
        CheckLifetimes(check);
        CheckSight(check);
        CheckSources(check);
        CheckLiveRows(check);
        CheckBookkeeping(check);
        Console.WriteLine("PASS #1293 R1 world model: one 14 s decay replaces every store lifetime, the own-sight bit keeps the 0.35 s grace, "
            + "Heard/Told never downgrade an eye or a Live row, Live rows never expire, Expire reports each row once and Reset clears.");
    }

    private static BlacksiteWorldModel Seen(ulong key, BlacksiteWorldClass cls, float at)
    {
        var world = new BlacksiteWorldModel();
        world.Saw(key, null, cls, Here, false, Member, Slot, at);
        return world;
    }

    // Runs the expiry the director runs every pass, then asks whether the row is still known.
    private static bool Present(BlacksiteWorldModel world, ulong key, float now)
    {
        world.Expire(now, new List<BlacksiteWorldRow>());
        return world.TryGet(key, out _);
    }

    private static void CheckLifetimes(Action<bool, string> check)
    {
        var target = Seen(Player, BlacksiteWorldClass.Player, 100f);
        check(Present(target, Player, 113.9f) && !Present(target, Player, 114.1f),
            "#1293 R1 replaces BlacksiteSoldierAI.TargetMemorySeconds 14: a Saw row out of sight is held at 13.9 s and expired after 14.1 s");

        var suppression = Seen(Player, BlacksiteWorldClass.Player, 100f);
        check(Present(suppression, Player, 104.1f) && Present(suppression, Player, 113.9f) && !Present(suppression, Player, 114.1f),
            "#1293 R1 replaces BlacksiteCombatController.SuppressionMemorySeconds 4: the engaged row (its last-known point) is still "
            + "present at 4.1 s and 13.9 s and gone after 14.1 s");

        var alerted = new BlacksiteWorldModel();
        alerted.Told(Crawler, null, BlacksiteWorldClass.Monster, Here, false, Teammate, 100f);
        check(Present(alerted, Crawler, 108.1f) && Present(alerted, Crawler, 113.9f) && !Present(alerted, Crawler, 114.1f),
            "#1293 R1 replaces BlacksiteSoldierAwareness ApproximateLifetimeSeconds 8 and ExactLifetimeSeconds 14: a Told alert row "
            + "outlives 8 s and expires after 14 s like every other row");

        var engaged = Seen(Crawler, BlacksiteWorldClass.Monster, 100f);
        check(Present(engaged, Crawler, 102.6f) && !Present(engaged, Crawler, 114.1f),
            "#1293 R1 replaces BlacksiteThreatMemory VisualReportLifetime 2.5 and EngagedSearchLifetime 40: a sighting is still known "
            + "at 2.6 s and searched for 14 s, not 40");

        var stimulus = new BlacksiteWorldModel();
        stimulus.Heard(BlacksiteWorldModel.StimulusKey, null, BlacksiteWorldClass.Unknown, Here, false, Member, 100f);
        check(Present(stimulus, BlacksiteWorldModel.StimulusKey, 112.1f) && !Present(stimulus, BlacksiteWorldModel.StimulusKey, 114.1f),
            "#1293 R1 replaces BlacksiteThreatMemory StimulusSearchLifetime 12: the kind-less stimulus row is held at 12.1 s and "
            + "expired after 14.1 s");

        Seen(Crawler, BlacksiteWorldClass.Monster, 100f).TryGet(Crawler, out var decaying);
        check(decaying.Confidence(100f) == 1f && Math.Abs(decaying.Confidence(107f) - .5f) < 1e-5f && decaying.Confidence(114f) == 0f,
            "#1293 R1 replaces BlacksiteThreatMemory ConfidenceDecayPerSecond 0.085 (halved for RecentlyEngagedSeconds 8): "
            + $"confidence falls linearly over MemorySeconds, 0.50 at 7 s (the deleted decay read 0.70), was {decaying.Confidence(107f):0.000}");

        var player = Seen(Player, BlacksiteWorldClass.Player, 100f);
        player.Unseen(Player, Slot, 100.4f);
        player.TryGet(Player, out var contact);
        check(!contact.InSight && Present(player, Player, 102.4f),
            "#1293 R1 replaces BlacksitePlayerKnowledge.VisualSeconds 2.5: 'visible' is the pass's own sight bit, gone 0.4 s after the "
            + "last sighting rather than 2.5 s, while the row itself stays known");
        check(!Present(player, Player, 114.1f),
            "#1293 R1 replaces BlacksitePlayerKnowledge AssistSeconds 18 and SearchSeconds 60 (identity kept until revoked): a player "
            + "row unseen for 14.1 s is expired, so the raid-long player search ends 14 s after the last contact");

        var witness = new BlacksiteWorldModel();
        witness.Live(Witness, null, BlacksiteWorldClass.Witness, Here, false, 100f);
        witness.TryGet(Witness, out var live);
        check(Present(witness, Witness, 200f) && live.Confidence(200f) == 1f
                && !BlacksiteWorldModel.Expired(BlacksiteWorldSource.Live, 100f, 1e6f),
            "#1293 R1 replaces the witness VisualSeconds 2.5 (BlacksiteObjectiveKnowledge): a Live row is never expired and keeps "
            + "confidence 1, so a witness whose position is known for 100 s (pass-7 M3) is still known");
    }

    private static void CheckSight(Action<bool, string> check)
    {
        var world = Seen(Player, BlacksiteWorldClass.Player, 100f);
        world.TryGet(Player, out var row);
        world.Unseen(Player, Slot, 100.3f);
        bool heldThroughPeek = row.SeenByMember(Slot) && row.InSight;
        world.Unseen(Player, Slot, 100.4f);
        check(heldThroughPeek && !row.SeenByMember(Slot) && !row.InSight && BlacksiteSightPolicy.VisualGraceSeconds < .4f,
            "#1293 R1 replaces BlacksiteCombatPolicy.LostSightGraceSeconds 0.8: the own-sight bit survives a 0.3 s corner peek and is "
            + $"cleared at 0.4 s (BlacksiteSightPolicy.VisualGraceSeconds {BlacksiteSightPolicy.VisualGraceSeconds:0.00})");
        check(world.Saw(Player, null, BlacksiteWorldClass.Player, Here, false, Member, Slot, 100.5f) == BlacksiteWorldChange.Reacquired
                && world.Saw(Player, null, BlacksiteWorldClass.Player, Here, false, Member, Slot, 100.6f) == BlacksiteWorldChange.Refreshed,
            "#1293 R1: a row nobody has had in sight past the grace is Reacquired by the next sighting; the one after it is a refresh");
        check(!row.SeenByMember(-1) && float.IsNegativeInfinity(row.MemberSawAt(-1)) && !row.Announce(-1)
                && !row.SeenByMember(BlacksiteWorldRow.SlotCount),
            "#1293 R1: slot -1 (an unslotted member) owns no sight bit, no sighting time and no announcement");

        var moving = new BlacksiteWorldModel();
        moving.Saw(Crawler, null, BlacksiteWorldClass.Monster, Vector3.zero, false, Member, Slot, 100f);
        moving.Saw(Crawler, null, BlacksiteWorldClass.Monster, new Vector3(1f, 0f, 0f), false, Member, Slot, 100.5f);
        moving.TryGet(Crawler, out var track);
        check(track.PredictedPosition(101f) == new Vector3(2f, 0f, 0f) && track.PredictedPosition(105f) == new Vector3(3f, 0f, 0f),
            "#1293 R1 replaces BlacksiteThreatMemory's velocity predictor: two consecutive sightings carry the row forward, clamped to "
            + $"BlacksiteSightPolicy.PredictionHorizonSeconds, was {track.PredictedPosition(101f)} / {track.PredictedPosition(105f)}");
        moving.Unseen(Crawler, Slot, 101f);
        moving.Heard(Crawler, null, BlacksiteWorldClass.Monster, Elsewhere, false, Teammate, 101.1f);
        check(track.Source == BlacksiteWorldSource.Heard && track.PredictedPosition(102f) == Elsewhere,
            "#1293 R1: a Heard point has no sighting behind it, so it is never extrapolated");
    }

    private static void CheckSources(Action<bool, string> check)
    {
        var world = new BlacksiteWorldModel();
        check(world.Told(Crawler, null, BlacksiteWorldClass.Monster, Here, false, Teammate, 100f) == BlacksiteWorldChange.New,
            "#1293 R1: a first report is a New row");
        world.TryGet(Crawler, out var told);
        check(told.Source == BlacksiteWorldSource.Told && !told.InSight && !told.SeenByMember(Slot) && !told.SeenByMember(OtherSlot)
                && float.IsNegativeInfinity(told.SawAt),
            "#1293 R1 replaces BlacksiteSoldierAwareness.ReportAlert's Approximate anchor (#314 locality is the Source field): a Told "
            + "row is not Saw and no member's eyes hold it");

        world.Saw(Player, null, BlacksiteWorldClass.Player, Here, false, Member, Slot, 100f);
        var heard = world.Heard(Player, null, BlacksiteWorldClass.Player, Elsewhere, false, Teammate, 100.1f);
        var radio = world.Told(Player, null, BlacksiteWorldClass.Player, Elsewhere, false, Teammate, 100.1f);
        world.TryGet(Player, out var seen);
        check(heard == BlacksiteWorldChange.None && radio == BlacksiteWorldChange.None && seen.Source == BlacksiteWorldSource.Saw
                && seen.Position == Here && seen.SeenBy == Member,
            "#1293 R1 replaces PropagateExactAwareness/PropagateAlert precedence: a Heard or Told write never downgrades a row a member has in sight");

        world.Live(Witness, null, BlacksiteWorldClass.Witness, Here, false, 100f);
        world.TryGet(Witness, out var witness);
        check(world.Heard(Witness, null, BlacksiteWorldClass.Monster, Elsewhere, false, Teammate, 100.1f) == BlacksiteWorldChange.None
                && world.Told(Witness, null, BlacksiteWorldClass.Monster, Elsewhere, false, Teammate, 100.1f) == BlacksiteWorldChange.None
                && witness.Source == BlacksiteWorldSource.Live && witness.Position == Here,
            "#1293 R1: a Heard or Told write never downgrades a Live row");
        world.Saw(Witness, null, BlacksiteWorldClass.Monster, Here, false, Member, Slot, 100.2f);
        check(witness.Source == BlacksiteWorldSource.Live && witness.Class == BlacksiteWorldClass.Witness && witness.SeenByMember(Slot),
            "#1293 R1: a sighting of a Live row adds the sight bit and keeps Live and its class");

        var alerts = new BlacksiteWorldModel();
        alerts.Told(Crawler, null, BlacksiteWorldClass.Monster, Here, false, Teammate, 100f);
        alerts.Heard(BlacksiteWorldModel.StimulusKey, null, BlacksiteWorldClass.Unknown, Elsewhere, false, Teammate, 101f);
        bool alertedToNewest = alerts.TryGetAlert(Slot, out var newest) && newest.Key == BlacksiteWorldModel.StimulusKey;
        alerts.Saw(Player, null, BlacksiteWorldClass.Player, Here, false, Member, Slot, 102f);
        check(alertedToNewest && !alerts.TryGetAlert(Slot, out _)
                && alerts.TryGetAlert(OtherSlot, out var teammateAlert) && teammateAlert.Key == Player,
            "#1293 R1 replaces BlacksiteSoldierAwareness TryGetAlertAnchor/IsAlertedWithoutContact: a member is alerted to the newest "
            + "threat row until its own eyes hold one");
    }

    private static void CheckLiveRows(Action<bool, string> check)
    {
        var world = new BlacksiteWorldModel();
        world.Live(Witness, null, BlacksiteWorldClass.Witness, Here, false, 100f);
        world.TryGet(Witness, out var row);
        world.Live(Witness, null, BlacksiteWorldClass.Witness, Elsewhere, true, 101f);
        check(row.SightMask == 0u && row.Position == Elsewhere && row.Outside && row.SeenAt == 101f,
            "#1293 R1 replaces the witness VisualSeconds 2.5 (#1271 S2 ii-a, the goal is the live body): a Live write moves the row "
            + "while no member has it in sight");
        check(row.Announce(Slot) && !row.Announce(Slot) && row.Announce(OtherSlot),
            "#1293 R1 replaces BlacksiteSoldierAwareness._announcedPlayers (#1271 S8, the sighted edge): Announce is true once per slot");
        world.ReleaseSlot(Slot);
        check(!row.Announce(Slot) && !row.Announce(OtherSlot),
            "#1293 R1 replaces BlacksiteObjectiveKnowledge's one witness call-out: releasing the announcer's slot (death or "
            + "unregister) does not re-arm a Witness row's announcement, so the call-out is not repeated");
        world.Saw(Crawler, null, BlacksiteWorldClass.Monster, Here, false, Member, Slot, 101f);
        world.TryGet(Crawler, out var monster);
        monster.Announce(Slot);
        world.ReleaseSlot(Slot);
        check(monster.Announce(Slot), "#1293 R1: a released slot's announcement is cleared on every other class, so its next holder announces");
        world.Forget(Witness);
        world.Live(Witness, null, BlacksiteWorldClass.Witness, Here, false, 102f);
        world.TryGet(Witness, out var again);
        check(again.Announce(Slot), "#1293 R1: a forgotten row that comes back Live is announced again");
    }

    private static void CheckBookkeeping(Action<bool, string> check)
    {
        var world = new BlacksiteWorldModel();
        int before = world.ChangeCount;
        world.Saw(Player, null, BlacksiteWorldClass.Player, Here, false, Member, Slot, 100f);
        world.Saw(Player, null, BlacksiteWorldClass.Player, Here, false, Member, Slot, 100.1f);
        int afterNew = world.ChangeCount;
        bool forgotNothing = !world.Forget(Crawler);
        check(afterNew == before + 1 && forgotNothing && world.ChangeCount == afterNew
                && world.Forget(Player) && world.ChangeCount == afterNew + 1,
            "#1293 R1 replaces RequestDecisionOnFreshContact's freshness test: ChangeCount moves on New and on a real Forget, never on a refresh");

        const ulong Hive = 404UL, Drive = 505UL;
        var game = new BlacksiteWorldModel();
        int quiet = game.ChangeCount;
        game.Live(Hive, null, BlacksiteWorldClass.Hazard, Here, false, 100f);
        bool hiveForgotten = game.Forget(Hive);
        game.Live(Witness, null, BlacksiteWorldClass.Witness, Here, false, 100f);
        game.Saw(Witness, null, BlacksiteWorldClass.Monster, Here, false, Member, Slot, 100f);
        game.Unseen(Witness, Slot, 101f);
        bool witnessReacquired = game.Saw(Witness, null, BlacksiteWorldClass.Monster, Here, false, Member, Slot, 102f)
            == BlacksiteWorldChange.Reacquired;
        game.Saw(Drive, null, BlacksiteWorldClass.Objective, Here, false, Member, Slot, 100f);
        int afterGameRows = game.ChangeCount;
        game.Saw(Crawler, null, BlacksiteWorldClass.Monster, Here, false, Member, Slot, 100f);
        check(hiveForgotten && witnessReacquired && afterGameRows == quiet && game.ChangeCount == quiet + 1,
            "#1293 R1: ChangeCount moves for threat rows only - a Live Hazard add and forget, a Witness reacquired and an "
            + "Objective sighting leave it alone, so they never re-decide the squad or bypass the player-assignment throttle; "
            + "a Monster New moves it");

        world.Saw(Player, null, BlacksiteWorldClass.Player, Here, false, Member, Slot, 100f);
        world.Told(Crawler, null, BlacksiteWorldClass.Monster, Here, false, Teammate, 100f);
        world.Live(Witness, null, BlacksiteWorldClass.Witness, Here, false, 100f);
        var expired = new List<BlacksiteWorldRow>();
        int first = world.Expire(114.1f, expired);
        int second = world.Expire(114.2f, expired);
        check(first == 2 && second == 0 && expired.Count == 2 && !ReferenceEquals(expired[0], expired[1])
                && world.Rows.Count == 1 && world.TryGet(Witness, out _),
            "#1293 R1 replaces LogMemoryDegradation's 'memory cleared' line: Expire returns each expired row exactly once and keeps the Live row");

        world.Saw(Player, null, BlacksiteWorldClass.Player, Here, false, Member, Slot, 120f);
        world.Reset();
        check(world.Rows.Count == 0 && !world.TryGet(Witness, out _) && !world.TryGet(Player, out _) && !world.HasThreat,
            "#1293 R1 replaces the director's three ThreatMemory.Reset and PlayerKnowledge.Reset calls: Reset clears every row");
    }
}
