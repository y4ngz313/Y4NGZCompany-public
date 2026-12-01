// The reward screen's groups, row budget, layout fit and announcement wire, run on the real
// Monitor Takeover sources: the host cuts with QuotaRewardScreen.Fit and every client decodes
// the same model from QuotaRewardScreenWire.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using Y4NGZCompany.ShipSystems.Takeover;

namespace ModuleDecouplingRegression
{
    internal static class QuotaRewardScreenChecks
    {
        private const QuotaRewardLineKind Route = QuotaRewardLineKind.ForcedRoute;
        private const QuotaRewardLineKind Contract = QuotaRewardLineKind.Contract;
        private const QuotaRewardLineKind Upgrade = QuotaRewardLineKind.FreeUpgrade;
        private const QuotaRewardLineKind Item = QuotaRewardLineKind.NextLandingItem;
        private const QuotaRewardLineKind Tokens = QuotaRewardLineKind.Tokens;
        private const QuotaRewardLineKind Credits = QuotaRewardLineKind.Credits;
        private const QuotaRewardLineKind Fuel = QuotaRewardLineKind.Fuel;

        internal static void Run(Action<bool, string> assert)
        {
            GroupsFollowTheLineKind(assert);
            BudgetShowsEveryLineThatFits(assert);
            BudgetCutsAndKeepsThePinnedLines(assert);
            BudgetNeverExceedsItsSlots(assert);
            RowsFitTheCanvas(assert);
            OneGroupKeepsItsHeadingAtTheTop(assert);
            AnnouncementWireRoundTripsAtItsCaps(assert);
            AnnouncementWireRefusesMalformedBlobs(assert);
            ProtocolRevisionIsFourAndTheMessageIsV2(assert);
        }

        private static void GroupsFollowTheLineKind(Action<bool, string> assert)
        {
            var granted = new[] { Upgrade, Item, Tokens, Credits, Fuel };
            var pinned = new[] { Route, Tokens, Credits, Fuel };
            foreach (QuotaRewardLineKind kind in Enum.GetValues(typeof(QuotaRewardLineKind)))
            {
                assert(QuotaRewardScreen.IsGranted(kind) == granted.Contains(kind),
                    kind + " must be in " + (granted.Contains(kind) ? "GRANTED" : "UNLOCKED") + ".");
                assert(QuotaRewardScreen.IsPinned(kind) == pinned.Contains(kind),
                    kind + (pinned.Contains(kind) ? " must" : " must not") + " be pinned.");
            }
        }

        private static void BudgetShowsEveryLineThatFits(Action<bool, string> assert)
        {
            assert(QuotaRewardScreen.Fit(new QuotaRewardScreenLine[0]).IsEmpty, "0/0: no lines make an empty screen.");
            AssertScreen(assert, "1/0", Lines(Contract), new[] { "CONTRACT 1" }, 0, new string[0], 0);
            AssertScreen(assert, "0/4", Lines(Upgrade, Tokens, Credits, Fuel),
                new string[0], 0, new[] { "FREE UPGRADE 1", "TOKENS 2", "CREDITS 3", "FUEL 4" }, 0);
            AssertScreen(assert, "3/3", Lines(Route, Contract, Contract, Item, Credits, Fuel),
                new[] { "FORCED ROUTE 1", "CONTRACT 2", "CONTRACT 3" }, 0, new[] { "NEXT LANDING 4", "CREDITS 5", "FUEL 6" }, 0);
        }

        private static void BudgetCutsAndKeepsThePinnedLines(Action<bool, string> assert)
        {
            AssertScreen(assert, "9/2", Lines(Repeat(Contract, 9).Concat(new[] { Credits, Fuel }).ToArray()),
                new[] { "CONTRACT 1", "CONTRACT 2", "CONTRACT 3", "CONTRACT 4" }, 5, new[] { "CREDITS 10", "FUEL 11" }, 0);

            AssertScreen(assert, "2/9", Lines(new[] { Contract, Contract }.Concat(Repeat(Upgrade, 6)).Concat(new[] { Tokens, Credits, Fuel }).ToArray()),
                new[] { "CONTRACT 1", "CONTRACT 2" }, 0, new[] { "FREE UPGRADE 3", "TOKENS 9", "CREDITS 10", "FUEL 11" }, 5);

            AssertScreen(assert, "12/12", Lines(new[] { Route }.Concat(Repeat(Contract, 11)).Concat(Repeat(Item, 9)).Concat(new[] { Tokens, Credits, Fuel }).ToArray()),
                new[] { "FORCED ROUTE 1", "CONTRACT 2" }, 10, new[] { "TOKENS 22", "CREDITS 23", "FUEL 24" }, 9);

            AssertScreen(assert, "route + 10", Lines(new[] { Route }.Concat(Repeat(Contract, 10)).ToArray()),
                new[] { "FORCED ROUTE 1", "CONTRACT 2", "CONTRACT 3", "CONTRACT 4", "CONTRACT 5", "CONTRACT 6", "CONTRACT 7" }, 4,
                new string[0], 0);

            AssertScreen(assert, "route + 10 with credits", Lines(new[] { Route }.Concat(Repeat(Contract, 10)).Concat(new[] { Credits }).ToArray()),
                new[] { "FORCED ROUTE 1", "CONTRACT 2", "CONTRACT 3", "CONTRACT 4", "CONTRACT 5" }, 6, new[] { "CREDITS 12" }, 0);

            // Both groups cut: 11 UNLOCKED lines with the route, 6 GRANTED with all three payouts.
            AssertScreen(assert, "route + 10 / 3 items + payouts", Lines(new[] { Route }.Concat(Repeat(Contract, 10)).Concat(Repeat(Item, 3))
                    .Concat(new[] { Tokens, Credits, Fuel }).ToArray()),
                new[] { "FORCED ROUTE 1", "CONTRACT 2" }, 9, new[] { "TOKENS 15", "CREDITS 16", "FUEL 17" }, 3);

            // The forced route is pinned wherever it stands, and +K MORE counts what is left out.
            QuotaRewardScreen screen = QuotaRewardScreen.Fit(Lines(Repeat(Contract, 9).Concat(new[] { Route }).ToArray()));
            assert(screen.Unlocked.Contains("FORCED ROUTE 10") && screen.UnlockedHidden == 3 && screen.UnlockedRows == 8
                   && QuotaRewardScreen.MoreText(screen.UnlockedHidden) == "+3 MORE",
                "A forced route after the cut point must still show, with +3 MORE closing the group.");
        }

        // Every mix of up to 12 lines a group can hold, with and without each pinned line.
        private static void BudgetNeverExceedsItsSlots(Action<bool, string> assert)
        {
            int failures = 0;
            for (int route = 0; route <= 1; route++)
            for (int contracts = 0; contracts + route <= 12; contracts++)
            for (int pins = 0; pins < 8; pins++)
            for (int items = 0; items <= 12; items++)
            {
                var payouts = new[] { Tokens, Credits, Fuel }.Where((_, bit) => (pins & (1 << bit)) != 0).ToArray();
                if (items + payouts.Length > 12) continue;
                var kinds = Repeat(Route, route).Concat(Repeat(Contract, contracts))
                    .Concat(Repeat(Upgrade, items)).Concat(payouts).ToArray();
                QuotaRewardScreenLine[] lines = Lines(kinds);
                QuotaRewardScreen screen = QuotaRewardScreen.Fit(lines);

                string[] unlockedIn = lines.Where(l => !QuotaRewardScreen.IsGranted(l.Kind)).Select(l => l.Text).ToArray();
                string[] grantedIn = lines.Where(l => QuotaRewardScreen.IsGranted(l.Kind)).Select(l => l.Text).ToArray();
                int slots = QuotaRewardScreen.Slots(unlockedIn.Length > 0 && grantedIn.Length > 0);
                bool fits = unlockedIn.Length + grantedIn.Length <= slots;
                bool ok = screen.UnlockedRows + screen.GrantedRows <= slots
                          && screen.Unlocked.Count + screen.UnlockedHidden == unlockedIn.Length
                          && screen.Granted.Count + screen.GrantedHidden == grantedIn.Length
                          && IsInOrder(screen.Unlocked, unlockedIn) && IsInOrder(screen.Granted, grantedIn)
                          && lines.Where(l => QuotaRewardScreen.IsPinned(l.Kind))
                              .All(l => screen.Unlocked.Contains(l.Text) || screen.Granted.Contains(l.Text))
                          && (!fits || screen.UnlockedHidden + screen.GrantedHidden == 0)
                          && (fits || screen.UnlockedRows + screen.GrantedRows == slots)
                          && QuotaRewardScreenLayout.BodyBottom(screen.UnlockedRows, screen.GrantedRows)
                             <= QuotaRewardScreenLayout.BodyBottomLimit;
                if (!ok && failures++ < 5)
                    assert(false, $"Budget broke its rules for route={route} contracts={contracts} upgrades={items} payouts={payouts.Length}.");
            }
            assert(failures == 0, failures + " line mixes broke the budget's rules.");
        }

        private static void RowsFitTheCanvas(Action<bool, string> assert)
        {
            float limit = QuotaRewardScreenLayout.BodyBottomLimit;
            for (int unlocked = 1; unlocked < QuotaRewardScreen.SlotsWithBothGroups; unlocked++)
            {
                int granted = QuotaRewardScreen.SlotsWithBothGroups - unlocked;
                assert(QuotaRewardScreenLayout.BodyBottom(unlocked, granted) <= limit,
                    $"{unlocked} UNLOCKED and {granted} GRANTED rows must end above y {limit}.");
                assert(QuotaRewardScreenLayout.BodyBottom(unlocked, granted + 1) > limit,
                    $"An eighth row with both groups must not fit ({unlocked}/{granted + 1}).");
            }
            int one = QuotaRewardScreen.SlotsWithOneGroup;
            assert(QuotaRewardScreenLayout.BodyBottom(one, 0) <= limit && QuotaRewardScreenLayout.BodyBottom(0, one) <= limit,
                $"{one} rows of one group must end above y {limit}.");
            assert(QuotaRewardScreenLayout.BodyBottom(one + 1, 0) > limit, "A ninth row of one group must not fit.");
        }

        // A screen with one group shows that group's heading at the body top, where UNLOCKED's
        // would be, with its first row right under it.
        private static void OneGroupKeepsItsHeadingAtTheTop(Action<bool, string> assert)
        {
            QuotaRewardScreen grantedOnly = QuotaRewardScreen.Fit(Lines(Upgrade, Credits));
            float headingTop = QuotaRewardScreenLayout.GrantedHeadingTop(grantedOnly.UnlockedRows);
            assert(grantedOnly.UnlockedRows == 0 && headingTop == QuotaRewardScreenLayout.BodyTop
                   && QuotaRewardScreenLayout.RowTop(headingTop, 0) == QuotaRewardScreenLayout.BodyTop + QuotaRewardScreenLayout.HeadingHeight,
                "A GRANTED-only screen must put its heading at the body top, its first row under it.");
            assert(QuotaRewardScreenLayout.GrantedHeadingTop(1) > QuotaRewardScreenLayout.BodyTop + QuotaRewardScreenLayout.HeadingHeight,
                "With UNLOCKED rows, the GRANTED heading must sit below them.");
        }

        private static void AnnouncementWireRoundTripsAtItsCaps(Action<bool, string> assert)
        {
            // 125 bytes each: ASCII, two-byte letters, and four-byte pairs.
            string ascii = new string('A', QuotaRewardScreen.LineMaxBytes);
            string twoByte = new string('\u00C9', 62) + "A";
            string pairs = string.Concat(Enumerable.Repeat("\uD83D\uDE80", 31)) + "A";
            var full = new QuotaRewardScreen(
                new[] { ascii, twoByte, pairs, ascii, twoByte, pairs, ascii, twoByte }, 0, new string[0], 0);
            byte[] blob = QuotaRewardScreenWire.Encode(full);
            assert(blob.Length == QuotaRewardScreenWire.MaxBlobBytes,
                $"Eight full lines must encode to the {QuotaRewardScreenWire.MaxBlobBytes}-byte cap; got {blob.Length}.");
            assert(QuotaRewardScreenWire.TryDecode(blob, out QuotaRewardScreen decoded) && SameScreen(full, decoded),
                "Eight full lines must decode to the same screen.");

            var both = new QuotaRewardScreen(new[] { "FORCED ROUTE · TITAN", "CONTRACT · PAYLOAD" }, 10,
                new[] { "+2 TOKENS PER PLAYER", "+100 CREDITS", "+25 FUEL" }, 9);
            assert(QuotaRewardScreenWire.TryDecode(QuotaRewardScreenWire.Encode(both), out decoded) && SameScreen(both, decoded),
                "A cut screen with both groups and their hidden counts must decode unchanged.");

            // A line over the cap is cut by the host, never inside a pair, and the host shows the cut line.
            string longLine = "FREE UPGRADE · " + string.Concat(Enumerable.Repeat("\uD83D\uDE80", 40));
            QuotaRewardScreen cut = QuotaRewardScreen.Fit(new[] { new QuotaRewardScreenLine(Upgrade, longLine) });
            string shown = cut.Granted[0];
            assert(Encoding.UTF8.GetByteCount(shown) <= QuotaRewardScreen.LineMaxBytes
                   && longLine.StartsWith(shown, StringComparison.Ordinal) && !char.IsHighSurrogate(shown[shown.Length - 1]),
                "A line over 125 bytes must be cut on a character boundary.");
            assert(QuotaRewardScreenWire.TryDecode(QuotaRewardScreenWire.Encode(cut), out decoded)
                   && decoded.Granted[0] == shown,
                "A client must decode exactly the cut line the host shows.");
        }

        private static void AnnouncementWireRefusesMalformedBlobs(Action<bool, string> assert)
        {
            var screen = new QuotaRewardScreen(new[] { "CONTRACT · PAYLOAD" }, 2, new[] { "+100 CREDITS" }, 0);
            byte[] good = QuotaRewardScreenWire.Encode(screen);
            assert(QuotaRewardScreenWire.TryDecode(good, out _), "The reference blob must decode.");

            Refuse(assert, null, "a null blob");
            Refuse(assert, new byte[0], "an empty blob");
            byte[] format = (byte[])good.Clone();
            format[0] = 2;
            Refuse(assert, format, "an unknown format byte");
            for (int length = 1; length < good.Length; length++)
                Refuse(assert, good.Take(length).ToArray(), "a blob cut to " + length + " bytes");
            Refuse(assert, good.Concat(new byte[] { 0 }).ToArray(), "a trailing byte");

            Refuse(assert, Blob(Group(Enumerable.Repeat("A", 9).ToArray(), 0), Group(new string[0], 0)), "nine lines");
            Refuse(assert, Blob(Group(Enumerable.Repeat("A", 8).ToArray(), 1), Group(new string[0], 0)), "eight lines and +K MORE");
            Refuse(assert, Blob(Group(Enumerable.Repeat("A", 4).ToArray(), 0), Group(Enumerable.Repeat("B", 4).ToArray(), 0)),
                "eight rows with both groups");
            Refuse(assert, Blob(Group(new string[0], 4), Group(new[] { "B" }, 0)), "a hidden count with no lines");
            Refuse(assert, Blob(Group(new[] { new string('A', QuotaRewardScreen.LineMaxBytes + 1) }, 0), Group(new string[0], 0)),
                "a line over 125 bytes");
            Refuse(assert, Blob(RawGroup(new byte[] { 0xFF, 0xFE }), Group(new string[0], 0)), "bytes that are not UTF-8");
        }

        // The revision and the message name are what a peer on another build is refused by and
        // listens for; both move together. The revision is read from the built Debug plugin.
        private static void ProtocolRevisionIsFourAndTheMessageIsV2(Action<bool, string> assert)
        {
            assert(QuotaRewardScreenWire.MessageName == "Y4NGZCompany.QuotaUnlockAnnouncement.v2",
                "The reward screen must travel as Y4NGZCompany.QuotaUnlockAnnouncement.v2.");
            string path = Path.Combine(RepoRoot.Find(), "src", "Y4NGZMonitorTakeover", "bin", "Debug", "Y4NGZMonitorTakeover.dll");
            if (!File.Exists(path))
            {
                assert(false, "The revision row needs the built Debug Monitor Takeover plugin: " + path);
                return;
            }

            int revision;
            try
            {
                revision = ReadProtocolRevision(path);
            }
            catch (Exception ex)
            {
                assert(false, "The revision row cannot read " + path + ": " + ex.Message);
                return;
            }

            assert(revision == 4, "MonitorTakeoverProtocolRevision must be 4, so a revision-3 peer is refused; read " + revision + " from " + path + ".");
        }

        // The compiled MonitorTakeoverPlugin.MonitorTakeoverProtocolRevision constant, or -1.
        private static int ReadProtocolRevision(string path)
        {
            using FileStream stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            MetadataReader metadata = pe.GetMetadataReader();
            foreach (TypeDefinitionHandle typeHandle in metadata.TypeDefinitions)
            {
                TypeDefinition type = metadata.GetTypeDefinition(typeHandle);
                if (metadata.GetString(type.Namespace) != "Y4NGZCompany.ShipSystems.Takeover"
                    || metadata.GetString(type.Name) != "MonitorTakeoverPlugin")
                    continue;
                foreach (FieldDefinitionHandle fieldHandle in type.GetFields())
                {
                    FieldDefinition field = metadata.GetFieldDefinition(fieldHandle);
                    if (metadata.GetString(field.Name) != "MonitorTakeoverProtocolRevision" || field.GetDefaultValue().IsNil) continue;
                    Constant value = metadata.GetConstant(field.GetDefaultValue());
                    return value.TypeCode == ConstantTypeCode.Int32 ? metadata.GetBlobReader(value.Value).ReadInt32() : -1;
                }
            }

            return -1;
        }

        // ================================================== helpers

        // Line i (1-based) of a kind reads "<KIND> i", so a test can tell which lines survived.
        private static QuotaRewardScreenLine[] Lines(params QuotaRewardLineKind[] kinds) =>
            kinds.Select((kind, i) => new QuotaRewardScreenLine(kind, Label(kind) + " " + (i + 1))).ToArray();

        private static string Label(QuotaRewardLineKind kind)
        {
            switch (kind)
            {
                case Route: return "FORCED ROUTE";
                case Upgrade: return "FREE UPGRADE";
                case Item: return "NEXT LANDING";
                default: return kind.ToString().ToUpperInvariant();
            }
        }

        private static IEnumerable<QuotaRewardLineKind> Repeat(QuotaRewardLineKind kind, int count) => Enumerable.Repeat(kind, count);

        private static bool IsInOrder(IReadOnlyList<string> shown, string[] all)
        {
            int at = 0;
            foreach (string line in shown)
            {
                while (at < all.Length && all[at] != line) at++;
                if (at++ == all.Length) return false;
            }
            return true;
        }

        private static bool SameScreen(QuotaRewardScreen a, QuotaRewardScreen b) =>
            a.Unlocked.SequenceEqual(b.Unlocked) && a.UnlockedHidden == b.UnlockedHidden
            && a.Granted.SequenceEqual(b.Granted) && a.GrantedHidden == b.GrantedHidden;

        private static void AssertScreen(
            Action<bool, string> assert, string name, QuotaRewardScreenLine[] lines,
            string[] unlocked, int unlockedHidden, string[] granted, int grantedHidden)
        {
            QuotaRewardScreen screen = QuotaRewardScreen.Fit(lines);
            assert(SameScreen(screen, new QuotaRewardScreen(unlocked, unlockedHidden, granted, grantedHidden)),
                $"{name}: expected [{string.Join(", ", unlocked)}] +{unlockedHidden} / [{string.Join(", ", granted)}] +{grantedHidden}, "
                + $"got [{string.Join(", ", screen.Unlocked)}] +{screen.UnlockedHidden} / [{string.Join(", ", screen.Granted)}] +{screen.GrantedHidden}.");
        }

        private static void Refuse(Action<bool, string> assert, byte[] blob, string what) =>
            assert(!QuotaRewardScreenWire.TryDecode(blob, out _), "The decoder must refuse " + what + ".");

        private static byte[] Group(string[] lines, int hidden)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((byte)lines.Length);
                foreach (string line in lines)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(line);
                    writer.Write((ushort)bytes.Length);
                    writer.Write(bytes);
                }
                writer.Write((ushort)hidden);
                writer.Flush();
                return stream.ToArray();
            }
        }

        private static byte[] RawGroup(byte[] line)
        {
            var group = new List<byte> { 1 };
            group.AddRange(BitConverter.GetBytes((ushort)line.Length));
            group.AddRange(line);
            group.AddRange(BitConverter.GetBytes((ushort)0));
            return group.ToArray();
        }

        private static byte[] Blob(byte[] unlocked, byte[] granted) =>
            new[] { QuotaRewardScreenWire.FormatVersion }.Concat(unlocked).Concat(granted).ToArray();
    }
}
