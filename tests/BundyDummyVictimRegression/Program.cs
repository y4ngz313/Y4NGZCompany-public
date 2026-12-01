using System;
using System.Collections.Generic;
using Y4NGZCompany.Escalations.Bundy;
using static Checks;

class Program
{
    static bool IsDummy(string name) => name.StartsWith("Dummy", StringComparison.Ordinal);

    static void CheckFiltered(string[] candidates, string[] expected, string label)
    {
        var list = new List<string>(candidates);
        BundyDummyVictimPolicy.KeepOnlyDummiesWhenAny(list, IsDummy);
        bool same = list.Count == expected.Length;
        for (int i = 0; same && i < expected.Length; i++)
            same = list[i] == expected[i];
        Check(same, label + ": [" + string.Join(", ", candidates) + "] -> [" + string.Join(", ", list) + "]");
    }

    static void Main()
    {
        CheckFiltered(
            new[] { "host", "Dummy 1", "p2", "Dummy 2" },
            new[] { "Dummy 1", "Dummy 2" },
            "dummy present -> Stranger candidate set is dummies only");
        CheckFiltered(new[] { "Dummy 1" }, new[] { "Dummy 1" }, "dummy present -> Stranger candidate set is dummies only");
        CheckFiltered(
            new[] { "Dummy 1", "host", "p2" },
            new[] { "Dummy 1" },
            "dummy present -> Stranger candidate set is dummies only (real players after the dummy dropped)");

        CheckFiltered(new[] { "host", "p2" }, new[] { "host", "p2" }, "no dummy -> Stranger candidate set unchanged");
        CheckFiltered(new string[0], new string[0], "no dummy -> Stranger candidate set unchanged (empty)");

        Check(BundyDummyVictimPolicy.ShouldReselectStrangerTarget(true, false, true),
            "dummy appears after Bundy spawn while a real player is hunted -> target switches to the dummy");
        Check(!BundyDummyVictimPolicy.ShouldReselectStrangerTarget(true, false, false),
            "no dummy -> living real target kept");
        foreach (bool isDummy in new[] { false, true })
        foreach (bool anyDummy in new[] { false, true })
            Check(BundyDummyVictimPolicy.ShouldReselectStrangerTarget(false, isDummy, anyDummy),
                "dead target -> reselect (isDummy=" + isDummy + ", anyDummy=" + anyDummy + ")");
        Check(!BundyDummyVictimPolicy.ShouldReselectStrangerTarget(true, true, true),
            "living dummy target -> kept");

        Check(BundyDummyVictimPolicy.ShouldStartDummyFinisher(true, true, true, false),
            "dummy victim -> finisher chosen on first valid opportunity");
        Check(!BundyDummyVictimPolicy.ShouldStartDummyFinisher(true, false, true, false),
            "dummy victim, finisher clips not ready -> basic attack fallback");
        Check(!BundyDummyVictimPolicy.ShouldStartDummyFinisher(false, true, true, false),
            "dummy victim, no forced-critical gate -> basic attack fallback");
        Check(!BundyDummyVictimPolicy.ShouldStartDummyFinisher(true, true, true, true),
            "dummy victim, previous dummy window ended without a kill -> basic attack fallback");

        Check(!BundyDummyVictimPolicy.ShouldKeepDummyFinisherWindow(true, false),
            "dummy window whose slot stops being a dummy -> released");
        Check(BundyDummyVictimPolicy.ShouldKeepDummyFinisherWindow(false, false),
            "real player window -> kept");
        Check(BundyDummyVictimPolicy.ShouldKeepDummyFinisherWindow(true, true),
            "living dummy window -> kept");

        Check(!BundyDummyVictimPolicy.ShouldStartDummyFinisher(true, true, false, false),
            "real player victim -> unchanged gate: no dummy finisher");
        Check(!BundyDummyVictimPolicy.ShouldForceCritical(true, true, 100, 40, false),
            "real player victim -> unchanged gate: full health first hit does not force critical");
        Check(BundyDummyVictimPolicy.ShouldForceCritical(true, true, 60, 40, false),
            "real player victim -> unchanged gate: hurt survivor forces critical");
        Check(BundyDummyVictimPolicy.ShouldForceCritical(true, true, 20, 40, false),
            "real player victim -> unchanged gate: vanilla crit save forces critical");
        Check(!BundyDummyVictimPolicy.ShouldForceCritical(true, true, 20, 40, true),
            "real player victim -> unchanged gate: already critical lethal hit does not");
        Check(!BundyDummyVictimPolicy.ShouldForceCritical(true, true, 40, 60, false),
            "real player victim -> unchanged gate: lethal heavy hit does not");
        Check(!BundyDummyVictimPolicy.ShouldForceCritical(false, true, 60, 40, false),
            "real player victim -> unchanged gate: no gate, no forced critical");
        Check(!BundyDummyVictimPolicy.ShouldForceCritical(true, false, 20, 40, false),
            "host without Interactions: a crit-save hit opens no forced-critical window; the hit is plain");

        Check(BundyDummyVictimPolicy.IsHostDummy(true, true, true, false, false, false),
            "remote or listed player is never a dummy: host-owned unlisted slot is a dummy");
        Check(!BundyDummyVictimPolicy.IsHostDummy(true, false, true, false, false, false),
            "remote or listed player is never a dummy: not owned by the host");
        Check(!BundyDummyVictimPolicy.IsHostDummy(false, true, true, false, false, false),
            "remote or listed player is never a dummy: not the server");
        Check(!BundyDummyVictimPolicy.IsHostDummy(true, true, true, false, true, false),
            "remote or listed player is never a dummy: local player");
        Check(!BundyDummyVictimPolicy.IsHostDummy(true, true, true, false, false, true),
            "remote or listed player is never a dummy: ClientPlayerList maps its id to this slot");
        Check(!BundyDummyVictimPolicy.IsHostDummy(true, true, true, true, false, false),
            "remote or listed player is never a dummy: dead");
        Check(!BundyDummyVictimPolicy.IsHostDummy(true, true, false, false, false, false),
            "remote or listed player is never a dummy: not controlled");

        Console.WriteLine("Bundy dummy victim: " + Checks.Passed + " checks passed.");
    }
}
