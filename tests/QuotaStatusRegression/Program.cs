using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Y4NGZCompany.Core;
using Y4NGZCore.Modules.Quota;
using static Checks;

// The Employee File's quota facts: Core's snapshot as Y4NGZUpgrades binds it, the host's facts, the
// Y4NGZCompany.QuotaStatus.v1 codec and a client's receive decision, all on the real sources.
internal static class Program
{
    private const string Pair = "\uD83D\uDE80";

    private static int Main()
    {
        try
        {
            SnapshotShape();
            SnapshotReads();
            HostFacts();
            Wire();
            Receive();
        }
        catch (InvalidOperationException ex)
        {
            Console.WriteLine($"FAIL after {Checks.Passed} checks: {ex.Message}");
            return 1;
        }
        Console.WriteLine($"Quota status: {Checks.Passed} checks passed.");
        return 0;
    }

    // ================================================== Core's snapshot

    private static void SnapshotShape()
    {
        QuotaStatusSnapshot.Clear();

        // Bound as Y4NGZUpgrades' bridge binds it: the type by its full name, TryRead by its seven exact by-ref types,
        // then one object[7] per read.
        Type type = typeof(QuotaStatusSnapshot).Assembly.GetType("Y4NGZCore.Modules.Quota.QuotaStatusSnapshot", false);
        MethodInfo tryRead = type?.GetMethod("TryRead", BindingFlags.Public | BindingFlags.Static, null, new[]
        {
            typeof(int).MakeByRefType(), typeof(string).MakeByRefType(), typeof(bool).MakeByRefType(),
            typeof(int).MakeByRefType(), typeof(string).MakeByRefType(), typeof(int).MakeByRefType(),
            typeof(string).MakeByRefType(),
        }, null);
        Check(tryRead != null && tryRead.ReturnType == typeof(bool) && tryRead.GetParameters().All(p => p.IsOut),
            "QS-SHAPE1: Y4NGZCore.Modules.Quota.QuotaStatusSnapshot must have a public static bool TryRead(out int, out string, out bool, out int, out string, out int, out string), or Y4NGZUpgrades cannot bind the QUOTA block.");
        QuotaStatusSnapshot.Publish(4, "Blood Moon", true, 2, "MOON · TITAN, SUIT · GREEN SUIT", 1, "+100 CREDITS");
        var args = new object[7];
        bool read = (bool)tryRead.Invoke(null, args);
        Check(read && (int)args[0] == 4 && (string)args[1] == "Blood Moon" && (bool)args[2] && (int)args[3] == 2
              && (string)args[4] == "MOON · TITAN, SUIT · GREEN SUIT" && (int)args[5] == 1 && (string)args[6] == "+100 CREDITS",
            "QS-SHAPE1: the bound TryRead must return the published facts through its seven outs, in Publish's order.");
        QuotaStatusSnapshot.Clear();

        FieldInfo version = type.GetField("ProtocolVersion", BindingFlags.Public | BindingFlags.Static);
        Check(version != null && version.IsLiteral && version.FieldType == typeof(int) && (int)version.GetRawConstantValue() == 1,
            "QS-SHAPE2: QuotaStatusSnapshot.ProtocolVersion must be a public const int 1, the version Y4NGZUpgrades checks first.");

        string[] publicMembers = type
            .GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(member => member.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        MethodInfo publish = type.GetMethod("Publish", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo clear = type.GetMethod("Clear", BindingFlags.NonPublic | BindingFlags.Static);
        Check(type.IsPublic && type.IsAbstract && type.IsSealed
              && publicMembers.SequenceEqual(new[] { "ProtocolVersion", "TryRead" })
              && publish != null && publish.IsAssembly && clear != null && clear.IsAssembly,
            "QS-SHAPE3: QuotaStatusSnapshot must be a public static class whose only public members are ProtocolVersion and TryRead; Publish and Clear stay internal to Monitor Takeover. Public: " + string.Join(", ", publicMembers));
    }

    private static void SnapshotReads()
    {
        QuotaStatusSnapshot.Clear();
        Check(!QuotaStatusSnapshot.TryRead(out int quota, out string name, out bool showsNext, out int unlockCount,
                  out string unlocks, out int grantCount, out string grants)
              && quota == 0 && name == string.Empty && !showsNext && unlockCount == 0 && unlocks == string.Empty
              && grantCount == 0 && grants == string.Empty,
            "QS-READ1: with nothing published TryRead must be false with (0, \"\", false, 0, \"\", 0, \"\"), never a null string.");

        QuotaStatusSnapshot.Publish(4, "Blood Moon", true, 2, "A, B", 1, "C");
        Check(SnapshotIs(true, Facts(4, "Blood Moon", true, 2, "A, B", 1, "C")),
            "QS-READ2: TryRead must return exactly what Publish stated.");
        QuotaStatusSnapshot.Publish(0, null, false, -3, null, -1, null);
        Check(SnapshotIs(true, Facts(1, string.Empty, false, 0, string.Empty, 0, string.Empty)),
            "QS-READ2: Publish must read a quota below 1 as 1, a negative count as 0 and a null text as blank.");
        QuotaStatusSnapshot.Publish(-7, "N", true, 5, "U", 3, "G");
        Check(SnapshotIs(true, Facts(1, "N", true, 5, "U", 3, "G")),
            "QS-READ2: a negative quota must read 1 without touching the other facts.");

        QuotaStatusSnapshot.Clear();
        Check(SnapshotIs(false, Facts(0, string.Empty, false, 0, string.Empty, 0, string.Empty)),
            "QS-READ3: Clear must make TryRead false again and drop every published fact.");
    }

    // ================================================== the host's facts

    private static void HostFacts()
    {
        QuotaStatusSnapshot.Clear();
        string[] unlocks = { "FORCED ROUTE · TITAN", "CONTRACT · PAYLOAD" };
        string[] grants = { "+100 CREDITS" };

        Check(Make(completed: 3, name: " Blood Moon ", unlocks: unlocks, grants: grants, facts: out QuotaStatusFacts full)
              && Same(full, Facts(4, "Blood Moon", true, 2, "FORCED ROUTE · TITAN, CONTRACT · PAYLOAD", 1, "+100 CREDITS")),
            "QS-FACT1: a full section must give quota completed + 1, the trimmed name, each group's count and its lines joined by \", \".");
        Check(Make(completed: -2, facts: out QuotaStatusFacts first) && first.Quota == 1
              && QuotaStatusFacts.NextQuota(0) == 1 && QuotaStatusFacts.NextQuota(int.MaxValue) == int.MaxValue,
            "QS-FACT1: the quota must be one past the completed ones, never below 1 and never wrapping.");

        Check(Make(progression: false, name: "Blood Moon", unlocks: unlocks, grants: grants, facts: out QuotaStatusFacts off)
              && Same(off, Facts(4, "Blood Moon", false, 0, string.Empty, 0, string.Empty))
              && Make(progression: false, hasSection: false, unlocks: unlocks, facts: out QuotaStatusFacts offNoSection)
              && !offNoSection.ShowsNext,
            "QS-FACT2: with quota progression off nothing is next: shows-next off, both counts 0, both texts blank.");

        Check(Make(mode: QuotaMode.Nothing, name: "Blood Moon", unlocks: unlocks, grants: grants, facts: out QuotaStatusFacts nothing)
              && Same(nothing, Facts(4, "Blood Moon", false, 0, string.Empty, 0, string.Empty)),
            "QS-FACT3: Mode Nothing must show no next unlock or grant, whatever lines it was handed.");

        Check(Make(completed: 9, hasSection: false, name: "Ignored", facts: out QuotaStatusFacts bare)
              && Same(bare, Facts(10, string.Empty, false, 0, string.Empty, 0, string.Empty)),
            "QS-FACT4: no section and no lines gives the two quota rows only: no name, shows-next off.");

        Check(Make(completed: 9, hasSection: false, unlocks: new[] { "CONSTELLATION · OMEGA" }, facts: out QuotaStatusFacts external)
              && Same(external, Facts(10, string.Empty, true, 1, "CONSTELLATION · OMEGA", 0, string.Empty)),
            "QS-FACT5: no section but another mod's constellation line gives the four rows, as the reward screen would show it.");

        Check(Make(completed: 9, hasSection: false, grants: new[] { "+100 CREDITS" }, facts: out QuotaStatusFacts repeating)
              && Same(repeating, Facts(10, string.Empty, true, 0, string.Empty, 1, "+100 CREDITS")),
            "QS-FACT10: quota 10 has no section; the repeating reward's grant line gives the four rows with that line, no name.");

        Check(Make(mode: QuotaMode.TakeoverOnly, facts: out QuotaStatusFacts takeoverOnly)
              && Same(takeoverOnly, Facts(4, string.Empty, true, 0, string.Empty, 0, string.Empty)),
            "QS-FACT6: TakeoverOnly with nothing listed keeps the four rows, both groups empty (NONE).");
        Check(Make(mode: QuotaMode.RewardsOnly, unlocks: unlocks, grants: null, facts: out QuotaStatusFacts noGrants)
              && Same(noGrants, Facts(4, string.Empty, true, 2, "FORCED ROUTE · TITAN, CONTRACT · PAYLOAD", 0, string.Empty)),
            "QS-FACT6: a group with no lines must read count 0 and a blank text beside a full one.");
        Check(Make(unlocks: new[] { string.Empty, null }, grants: new[] { null, "+2 TOKENS PER PLAYER", string.Empty }, facts: out QuotaStatusFacts blanks)
              && Same(blanks, Facts(4, string.Empty, true, 0, string.Empty, 1, "+2 TOKENS PER PLAYER")),
            "QS-FACT6: a blank line must count nothing, or a count would travel with no text and every client would refuse it.");

        Check(!QuotaStatusFacts.TryMake(false, false, 3, true, true, QuotaMode.TakeoverAndRewards, "Blood Moon", unlocks, grants, out QuotaStatusFacts noGame)
              && noGame.Quota == 0
              && !QuotaStatusFacts.TryMake(true, true, 3, true, true, QuotaMode.TakeoverAndRewards, "Blood Moon", unlocks, grants, out QuotaStatusFacts challenge)
              && challenge.Quota == 0
              && !QuotaStatusSnapshot.TryRead(out _, out _, out _, out _, out _, out _, out _),
            "QS-FACT7: without a game state, or on a challenge-moon save, there are no facts: nothing is published or sent.");

        Check(Make(name: "   ", facts: out QuotaStatusFacts blank) && blank.QuotaName == string.Empty
              && Make(name: null, facts: out QuotaStatusFacts none) && none.QuotaName == string.Empty
              && Make(name: "\t Night Shift \t", facts: out QuotaStatusFacts padded) && padded.QuotaName == "Night Shift",
            "QS-FACT8: a blank or missing name must read blank (QUOTA N alone), and a name is trimmed.");

        FactsCutAtTheCaps();
    }

    private static void FactsCutAtTheCaps()
    {
        foreach ((string name, string expected) in new[]
        {
            // 200 bytes of two-byte characters: the 63rd would end at byte 126.
            (new string('\u00E9', 100), new string('\u00E9', 62)),
            // The four-byte pair would end at byte 127.
            (new string('a', 123) + Pair, new string('a', 123)),
            (new string('a', 121) + Pair, new string('a', 121) + Pair),
            ("  " + new string('a', 125) + "  ", new string('a', 125)),
        })
        {
            Check(Make(name: name, facts: out QuotaStatusFacts facts) && facts.QuotaName == expected,
                $"QS-FACT9: a {name.Length}-character name must be trimmed and cut by whole characters to {expected.Length} characters within 125 bytes.");
        }

        string[] many = Enumerable.Repeat("MOON · TITAN", 300).ToArray();
        string[] tooMany = Enumerable.Repeat("+1 CREDITS", 1500).ToArray();
        Check(Make(unlocks: many, grants: tooMany, facts: out QuotaStatusFacts capped)
              && capped.UnlockCount == 300 && capped.GrantCount == QuotaStatusWire.MaxCount
              && Bytes(capped.Unlocks) <= QuotaStatusWire.MaxListBytes && Bytes(capped.Unlocks) > QuotaStatusWire.MaxListBytes - 14
              && string.Join(", ", many).StartsWith(capped.Unlocks, StringComparison.Ordinal)
              && Bytes(capped.Grants) <= QuotaStatusWire.MaxListBytes
              && string.Join(", ", tooMany).StartsWith(capped.Grants, StringComparison.Ordinal),
            "QS-FACT9: a long group keeps its exact count (at most 999) while its text is the joined lines cut to 400 bytes.");

        foreach ((string line, string expected) in new[]
        {
            (new string('\u00E9', 300), new string('\u00E9', 200)),
            (new string('a', 399) + Pair, new string('a', 399)),
            (new string('a', 396) + Pair, new string('a', 396) + Pair),
        })
        {
            Check(Make(unlocks: new[] { line }, grants: new[] { line }, facts: out QuotaStatusFacts facts)
                  && facts.Unlocks == expected && facts.Grants == expected && facts.UnlockCount == 1 && facts.GrantCount == 1,
                $"QS-FACT9: a {line.Length}-character line must be cut by whole characters to {expected.Length} characters within 400 bytes.");
        }
    }

    // ================================================== the wire

    private static void Wire()
    {
        Check(QuotaStatusWire.MessageName == "Y4NGZCompany.QuotaStatus.v1" && QuotaStatusWire.Format == 1,
            "QS-WIRE1: the message is Y4NGZCompany.QuotaStatus.v1, format 1.");

        QuotaStatusFacts max = Facts(int.MaxValue, new string('a', 121) + Pair, true,
            QuotaStatusWire.MaxCount, new string('b', 400), QuotaStatusWire.MaxCount, new string('\u00E9', 200));
        QuotaStatusFacts[] samples =
        {
            max,
            Facts(1, string.Empty, false, 0, string.Empty, 0, string.Empty),
            Facts(3, "Night Shift", true, 0, string.Empty, 0, string.Empty),
            Facts(4, "Blood Moon", true, 2, "MOON · TITAN, SUIT · GREEN SUIT", 1, "+100 CREDITS"),
            Facts(7, "Crew\uFFFD", false, 0, string.Empty, 0, string.Empty),
        };
        foreach (QuotaStatusFacts sent in samples)
        {
            byte[] blob = QuotaStatusWire.Encode(in sent);
            QuotaStatusSnapshot.Clear();
            Check(QuotaStatusWire.TryDecode(blob, out QuotaStatusFacts got) && Same(sent, got)
                  && QuotaStatusWire.TryApply(blob) && SnapshotIs(true, sent),
                $"QS-WIRE1: quota {sent.Quota} (shows-next {sent.ShowsNext}, counts {sent.UnlockCount}/{sent.GrantCount}) must round-trip whole into the snapshot.");
        }
        Check(QuotaStatusWire.Encode(in max).Length == QuotaStatusWire.MaxEncodedBytes,
            "QS-WIRE1: facts at every cap must fill MaxEncodedBytes exactly.");

        foreach (QuotaStatusFacts sent in new[] { max, samples[3] })
        {
            byte[] good = QuotaStatusWire.Encode(in sent);
            for (int length = 0; length < good.Length; length++)
            {
                Check(!QuotaStatusWire.TryDecode(good.Take(length).ToArray(), out _),
                    $"QS-WIRE2: a blob cut to {length} of {good.Length} bytes must be rejected.");
            }
        }
        Check(!QuotaStatusWire.TryDecode(null, out _), "QS-WIRE2: a null blob must be rejected.");

        WireRejects();

        Check(QuotaStatusWire.MaxEncodedBytes == 945 && QuotaStatusWire.MaxEncodedBytes + sizeof(int) <= 1024,
            "QS-WIRE4: the largest blob is 945 bytes, 949 with its length: one unfragmented message.");
        QuotaStatusFacts oversized = Facts(9, new string('n', 1000), true, 999, new string('u', 5000), 999, new string('\u00E9', 5000));
        Check(QuotaStatusWire.Encode(in oversized).Length <= 1020,
            "QS-WIRE4: Encode must cut every string to its cap, so no blob passes 1020 bytes whatever the facts.");
    }

    private static void WireRejects()
    {
        byte[] control = Raw();
        Check(QuotaStatusWire.TryDecode(control, out QuotaStatusFacts decoded)
              && Same(decoded, Facts(4, "Blood Moon", true, 1, "MOON · TITAN", 1, "+100 CREDITS"))
              && control.SequenceEqual(QuotaStatusWire.Encode(Facts(4, "Blood Moon", true, 1, "MOON · TITAN", 1, "+100 CREDITS"))),
            "QS-WIRE3: the hand-written valid blob must be Encode's own bytes and decode, or the rejects below prove nothing.");
        Check(QuotaStatusWire.TryDecode(Raw(showsNext: 0, unlockCount: 0, grantCount: 0, unlocks: "", grants: ""), out _)
              && QuotaStatusWire.TryDecode(Raw(unlockCount: 0, grantCount: 0, unlocks: "", grants: ""), out _),
            "QS-WIRE3: shows-next off with nothing listed, and on with both groups empty, are valid.");

        var rejects = new (string rule, byte[] blob)[]
        {
            ("format 0", Raw(format: 0)),
            ("format 2", Raw(format: 2)),
            ("format 255", Raw(format: 255)),
            ("a trailing byte", Raw(trailing: new byte[] { 0 })),
            ("a length over MaxEncodedBytes", Raw(trailing: new byte[QuotaStatusWire.MaxEncodedBytes])),
            ("a 126-byte name", Raw(name: new string('a', 126))),
            ("a 401-byte unlock text", Raw(unlocks: new string('a', 401))),
            ("a 401-byte grant text", Raw(grants: new string('a', 401))),
            ("a name that is not UTF-8", Raw(nameBytes: new byte[] { 0xFF })),
            ("quota 0", Raw(quota: 0)),
            ("quota -1", Raw(quota: -1)),
            ("quota int.MinValue", Raw(quota: int.MinValue)),
            ("unlock count -1", Raw(unlockCount: -1)),
            ("unlock count 1000", Raw(unlockCount: 1000)),
            ("grant count -1", Raw(grantCount: -1)),
            ("grant count 1000", Raw(grantCount: 1000)),
            ("an unlock count with a blank text", Raw(unlocks: "")),
            ("a grant count with a blank text", Raw(grants: "")),
            ("an unlock text with count 0", Raw(unlockCount: 0)),
            ("a grant text with count 0", Raw(grantCount: 0)),
            ("an unlock count and text with shows-next off", Raw(showsNext: 0, grantCount: 0, grants: "")),
            ("a grant count and text with shows-next off", Raw(showsNext: 0, unlockCount: 0, unlocks: "")),
            ("an unlock text alone with shows-next off", Raw(showsNext: 0, unlockCount: 0, grantCount: 0, grants: "")),
            ("a grant count alone with shows-next off", Raw(showsNext: 0, unlockCount: 0, unlocks: "", grants: "")),
            ("shows-next 2", Raw(showsNext: 2)),
            ("shows-next 255", Raw(showsNext: 255)),
        };
        foreach ((string rule, byte[] blob) in rejects)
        {
            QuotaStatusSnapshot.Clear();
            Check(!QuotaStatusWire.TryDecode(blob, out _) && !QuotaStatusWire.TryApply(blob)
                  && !QuotaStatusSnapshot.TryRead(out _, out _, out _, out _, out _, out _, out _),
                $"QS-WIRE3: a blob with {rule} must be rejected and publish nothing.");
        }
    }

    // ================================================== a client's receive

    private static void Receive()
    {
        const ulong server = 0;
        Check(!QuotaStatusWire.ShouldRead(true, server, server) && !QuotaStatusWire.ShouldRead(true, 3, server),
            "QS-RECV1: the host must ignore the quota status, its own send to everyone included.");
        Check(!QuotaStatusWire.ShouldRead(false, 3, server) && QuotaStatusWire.ShouldRead(false, server, server),
            "QS-RECV2: a client must read the quota status from the server only.");

        QuotaStatusFacts kept = Facts(4, "Blood Moon", true, 1, "MOON · TITAN", 1, "+100 CREDITS");
        QuotaStatusSnapshot.Clear();
        Check(QuotaStatusWire.TryApply(QuotaStatusWire.Encode(in kept)) && SnapshotIs(true, kept),
            "QS-RECV3: a valid message must publish its facts.");
        byte[] good = QuotaStatusWire.Encode(in kept);
        foreach (byte[] bad in new[] { null, new byte[0], good.Take(good.Length - 1).ToArray(), Raw(quota: 0), Raw(format: 2) })
        {
            Check(!QuotaStatusWire.TryApply(bad) && SnapshotIs(true, kept),
                "QS-RECV3: a bad message must keep the previous facts whole.");
        }

        // The host's amount is the one shown: the receive path reads only the message, never this peer's config.
        QuotaStatusFacts hostRepeating = Facts(11, string.Empty, true, 0, string.Empty, 1, "+250 CREDITS");
        Check(QuotaStatusWire.TryApply(QuotaStatusWire.Encode(in hostRepeating)) && SnapshotIs(true, hostRepeating),
            "QS-RECV5: a client must show the repeating grant the host encoded, at the host's amount.");
        QuotaStatusSnapshot.Clear();

        Check(!QuotaStatusWire.AcceptsLength(0) && !QuotaStatusWire.AcceptsLength(-1) && !QuotaStatusWire.AcceptsLength(int.MinValue)
              && !QuotaStatusWire.AcceptsLength(QuotaStatusWire.MaxEncodedBytes + 1) && !QuotaStatusWire.AcceptsLength(int.MaxValue)
              && QuotaStatusWire.AcceptsLength(1) && QuotaStatusWire.AcceptsLength(QuotaStatusWire.MaxEncodedBytes),
            "QS-RECV4: the outer length must be 1 to MaxEncodedBytes before any array is allocated for it.");
    }

    // ================================================== helpers

    private static bool Make(
        out QuotaStatusFacts facts, int completed = 3, bool progression = true, bool hasSection = true,
        QuotaMode mode = QuotaMode.TakeoverAndRewards, string name = "", string[] unlocks = null, string[] grants = null) =>
        QuotaStatusFacts.TryMake(true, false, completed, progression, hasSection, mode, name, unlocks, grants, out facts);

    private static QuotaStatusFacts Facts(
        int quota, string name, bool showsNext, int unlockCount, string unlocks, int grantCount, string grants) =>
        new QuotaStatusFacts(quota, name, showsNext, unlockCount, unlocks, grantCount, grants);

    private static bool Same(QuotaStatusFacts a, QuotaStatusFacts b) =>
        a.Quota == b.Quota && a.QuotaName == b.QuotaName && a.ShowsNext == b.ShowsNext
        && a.UnlockCount == b.UnlockCount && a.Unlocks == b.Unlocks && a.GrantCount == b.GrantCount && a.Grants == b.Grants;

    private static bool SnapshotIs(bool published, QuotaStatusFacts expected)
    {
        bool read = QuotaStatusSnapshot.TryRead(out int quota, out string name, out bool showsNext, out int unlockCount,
            out string unlocks, out int grantCount, out string grants);
        return read == published && name != null && unlocks != null && grants != null
            && Same(Facts(quota, name, showsNext, unlockCount, unlocks, grantCount, grants), expected);
    }

    private static int Bytes(string value) => Encoding.UTF8.GetByteCount(value);

    // The v1 layout written by hand, so each reject row breaks exactly one rule of an otherwise valid blob.
    private static byte[] Raw(
        byte format = 1, int quota = 4, byte showsNext = 1, int unlockCount = 1, int grantCount = 1,
        string name = "Blood Moon", string unlocks = "MOON · TITAN", string grants = "+100 CREDITS",
        byte[] nameBytes = null, byte[] trailing = null)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(format);
            writer.Write(quota);
            writer.Write(showsNext);
            writer.Write(unlockCount);
            writer.Write(grantCount);
            foreach (byte[] field in new[] { nameBytes ?? Encoding.UTF8.GetBytes(name), Encoding.UTF8.GetBytes(unlocks), Encoding.UTF8.GetBytes(grants) })
            {
                writer.Write((ushort)field.Length);
                writer.Write(field);
            }
            if (trailing != null)
                writer.Write(trailing);
            writer.Flush();
            return stream.ToArray();
        }
    }
}
