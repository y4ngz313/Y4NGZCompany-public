using System;
using System.Linq;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class ContractEffectSummaryChecks
    {
        internal static void Run()
        {
            RoundTripFollowsWireLevelOrder();
            RepeatedPlansShareTheTable();
            OldHostClearsPreviousSummaries();
            TruncatedTrailerPublishesNothing();
            UnknownIndexOnlyOmitsItsDirection();
            TextIsBoundedAsciiBeforeDeduplication();
            SummaryTextFitsWholeItemsAndAppendsHazardPay();
            SetSummaryReportsTableOverflow();
            TableBudgetOmitsLaterUniquePlans();
            Index255RemainsTheSentinel();
            MalformedTableClearsPreviousSummaries();
            ReplacementAndDisconnectLoseOldPlans();
            RevisionMovesOnlyWhenTheSummarySetChanges();
        }

        private static void RoundTripFollowsWireLevelOrder()
        {
            const string row = "[1702-S2b-F-05] summary pairs follow assignment indices, not ordinal or level id";
            byte[] wire = Encode(("QUOTA -15%", "-$20 CREDITS"), ("+$90 CREDITS", "QUOTA +$60"), ("", "QUOTA +10%"));
            var snapshot = new MoonContractEffectSummarySnapshot();
            Assert(snapshot.Read(wire, new[] { 8, 3, 42 }), row + ": complete trailer rejected");
            Assert(Summary(snapshot, 8) == "QUOTA -15%" && Summary(snapshot, 8, penalty: true) == "-$20 CREDITS", row + ": level 8");
            Assert(Summary(snapshot, 3) == "+$90 CREDITS" && Summary(snapshot, 3, penalty: true) == "QUOTA +$60", row + ": level 3");
            Assert(Summary(snapshot, 42) == "" && Summary(snapshot, 42, penalty: true) == "QUOTA +10%", row + ": level 42");
            Assert(Summary(snapshot, 0) == "", row + ": ordinal was mistaken for the level key");
        }

        private static void RepeatedPlansShareTheTable()
        {
            const string row = "[1702-S2b-F-06] repeated plans fit every moon without consuming the table budget twice";
            var pairs = Enumerable.Repeat(("QUOTA -15%", "-$20 CREDITS"), 1024).ToArray();
            byte[] wire = Encode(pairs);
            Assert(wire.Length == 1 + 1 + "QUOTA -15%".Length + 1 + "-$20 CREDITS".Length + 2048,
                row + ": repeated strings were written again");
            var snapshot = new MoonContractEffectSummarySnapshot();
            Assert(snapshot.Read(wire, Enumerable.Range(0, 1024).ToArray()), row);
            Assert(Summary(snapshot, 1023) == "QUOTA -15%" && Summary(snapshot, 1023, penalty: true) == "-$20 CREDITS",
                row + ": later moons lost repeated summaries");
        }

        private static void OldHostClearsPreviousSummaries()
        {
            const string row = "[1702-S2b-F-07] an old host's absent trailer cannot reuse old or local plans";
            var snapshot = Loaded(("+$25 CREDITS", "QUOTA +10%"));
            Assert(!snapshot.Read(ReadOnlySpan<byte>.Empty, new[] { 0 }), row + ": absent trailer accepted");
            Assert(Summary(snapshot, 0) == "" && Summary(snapshot, 0, penalty: true) == "", row);
            Assert(!snapshot.TryGetRemoteSummary(false, 0, ContractEffectDirection.Reward, out _),
                row + ": the host must retain its live config resolver");
        }

        private static void TruncatedTrailerPublishesNothing()
        {
            const string row = "[1702-S2b-F-08] every truncated table or entry pair clears summaries without a partial publication";
            byte[] wire = Encode(("QUOTA -15%", "-$20 CREDITS"), ("+$90 CREDITS", "QUOTA +$60"));
            var snapshot = new MoonContractEffectSummarySnapshot();
            int[] levels = { 7, 2 };
            for (int length = 0; length < wire.Length; length++)
            {
                Assert(snapshot.Read(wire, levels), row + ": seed cache");
                Assert(!snapshot.Read(wire.AsSpan(0, length), levels), row + ": accepted prefix " + length);
                Assert(Summary(snapshot, 7) == "" && Summary(snapshot, 2, penalty: true) == "",
                    row + ": partial or stale plan at length " + length);
            }
            // Read owns only the new summary cache, not the assignments/locks/LGU state the
            // runtime has already applied before passing this suffix. Failure is not an abort
            // signal for those earlier fields; the runtime intentionally ignores the bool.
        }

        private static void UnknownIndexOnlyOmitsItsDirection()
        {
            const string row = "[1702-S2b-F-09] unknown string indices omit only the affected direction";
            byte[] wire = Encode(("+$25 CREDITS", "QUOTA +10%"), ("QUOTA -15%", "-$20 CREDITS"));
            wire[wire.Length - 3] = 200;
            var snapshot = new MoonContractEffectSummarySnapshot();
            Assert(snapshot.Read(wire, new[] { 5, 9 }), row);
            Assert(Summary(snapshot, 5) == "+$25 CREDITS" && Summary(snapshot, 5, penalty: true) == "", row + ": damaged pair");
            Assert(Summary(snapshot, 9) == "QUOTA -15%" && Summary(snapshot, 9, penalty: true) == "-$20 CREDITS", row + ": unrelated pair");
        }

        private static void TextIsBoundedAsciiBeforeDeduplication()
        {
            const string row = "[1702-S2b-F-10] summary text is capped and sanitized before string-table identity";
            string raw = "A\u00e9\n" + new string('x', 100);
            string expected = "A??" + new string('x', 93);
            byte[] wire = Encode((raw, expected + "ignored tail"));
            Assert(wire.Length == 1 + 1 + 96 + 2, row + ": sanitized duplicates must share one slot");
            var snapshot = new MoonContractEffectSummarySnapshot();
            Assert(snapshot.Read(wire, new[] { 0 }), row);
            Assert(Summary(snapshot, 0) == expected && Summary(snapshot, 0, penalty: true) == expected, row);
        }

        private static void SummaryTextFitsWholeItemsAndAppendsHazardPay()
        {
            const string row = "[1955-S8-F-15] summary text keeps whole leading items, counts the rest and ends with hazard pay";
            ContractEffect[] nine = Enumerable.Range(0, 9)
                .Select(i => new ContractEffect(ContractEffectKind.Credits, 100001 + i)).ToArray();
            var reward = new ContractEffectPlan(ContractEffectDirection.Reward, nine);
            string[] items = nine.Select(effect => ContractEffectText.Format(effect, ContractEffectDirection.Reward)).ToArray();

            string text = ContractEffectSummaryText.Build(reward, 0);
            Assert(text == string.Join(", ", items.Take(4)) + ", +5 MORE", row + ": nine items over 96 characters read '" + text + "'");
            Assert(text.Length <= MoonContractEffectSummarySnapshot.MaxSummaryLength, row + ": text over the cap");

            string withHazard = ContractEffectSummaryText.Build(reward, 10);
            Assert(withHazard == string.Join(", ", items.Take(4)) + ", +6 MORE",
                row + ": hazard pay falling off must count in +N MORE, read '" + withHazard + "'");

            var oneCredit = new ContractEffectPlan(ContractEffectDirection.Reward, new[] { new ContractEffect(ContractEffectKind.Credits, 5) });
            Assert(ContractEffectSummaryText.Build(oneCredit, 10) == "+$5 CREDITS, HAZARD PAY: QUOTA -10%",
                row + ": hazard pay must come last on a reward");
            Assert(ContractEffectSummaryText.Build(oneCredit, 0) == ContractEffectText.Format(oneCredit),
                row + ": a short plan must read as the formatted effects");
            Assert(ContractEffectSummaryText.Build(ContractEffectPlan.Empty(ContractEffectDirection.Reward), 10) == "HAZARD PAY: QUOTA -10%",
                row + ": an empty reward with hazard pay shows hazard pay alone");
            Assert(ContractEffectSummaryText.Build(ContractEffectPlan.Empty(ContractEffectDirection.Reward), 0) == "",
                row + ": an empty reward without hazard pay is blank");

            var penalty = new ContractEffectPlan(ContractEffectDirection.Penalty, new[] { new ContractEffect(ContractEffectKind.Credits, 5) });
            Assert(ContractEffectSummaryText.Build(penalty, 10) == "-$5 CREDITS", row + ": a penalty never shows hazard pay");
            Assert(ContractEffectSummaryText.Build(ContractEffectPlan.Empty(ContractEffectDirection.Penalty), 10) == "",
                row + ": an empty penalty never shows hazard pay");

            string label = new string('x', 101);
            var longItem = new ContractEffectPlan(ContractEffectDirection.Reward,
                new[] { new ContractEffect(ContractEffectKind.NextLandingItem, 1, "Long", label) });
            Assert(ContractEffectText.Format(longItem).Length == 120, row + ": the long item must be 120 characters");
            Assert(ContractEffectSummaryText.Build(longItem, 0) == "+1 MORE", row + ": one item over the cap reads +1 MORE");
            Assert(ContractEffectSummaryFit.Fit(new[] { new string('y', 120) }, 96) == "+1 MORE", row + ": Fit of one long item");
            Assert(ContractEffectSummaryFit.Fit(new string[0], 96) == "", row + ": Fit of no items");
        }

        private static void SetSummaryReportsTableOverflow()
        {
            const string row = "[1955-S8-F-16] SetSummary says false only for a text the full string table cannot hold";
            var snapshot = new MoonContractEffectSummarySnapshot();
            snapshot.BeginWrite(14);
            Assert(snapshot.SetSummary(0, ContractEffectDirection.Reward, ""), row + ": blank");
            Assert(snapshot.SetSummary(0, ContractEffectDirection.Penalty, "   "), row + ": whitespace");
            for (int i = 0; i < 10; i++)
                Assert(snapshot.SetSummary(i, ContractEffectDirection.Reward, new string((char)('A' + i), 96)), row + ": text " + i + " fits");
            Assert(!snapshot.SetSummary(10, ContractEffectDirection.Reward, new string('K', 96)), row + ": the 11th distinct 96-char text must not fit");
            Assert(snapshot.SetSummary(11, ContractEffectDirection.Reward, new string('A', 96)), row + ": a repeat of a stored text fits");
            Assert(snapshot.SetSummary(12, ContractEffectDirection.Reward, new string('Z', 53)), row + ": a short text that fits the remaining bytes");
            Assert(!snapshot.SetSummary(13, ContractEffectDirection.Reward, "NEW"), row + ": a text after the table is full");
        }

        private static void TableBudgetOmitsLaterUniquePlans()
        {
            const string row = "[1702-S2b-F-11] full table drops later unique summaries but preserves repeats";
            var pairs = Enumerable.Range(0, 1024).Select(_ => (Reward: "", Penalty: "")).ToArray();
            for (int i = 0; i < 11; i++)
                pairs[i] = (new string((char)('A' + i), 96), "");
            pairs[11] = (pairs[0].Reward, "");
            pairs[12] = (new string('Z', 53), ""); // Exactly fills the remaining 54 table bytes.
            pairs[13] = ("NEW", "");
            byte[] wire = Encode(pairs);
            Assert(wire.Length == 3073, row + ": maximum trailer size");
            var snapshot = new MoonContractEffectSummarySnapshot();
            Assert(snapshot.Read(wire, Enumerable.Range(0, 1024).ToArray()), row);
            Assert(Summary(snapshot, 9) == pairs[9].Reward && Summary(snapshot, 10) == "", row + ": first-fit cutoff");
            Assert(Summary(snapshot, 11) == pairs[0].Reward && Summary(snapshot, 12) == pairs[12].Reward && Summary(snapshot, 13) == "",
                row + ": repeat or remaining-space behavior");
        }

        private static void Index255RemainsTheSentinel()
        {
            const string row = "[1702-S2b-F-12] 255 strings do not turn the no-summary index into a string";
            var pairs = Enumerable.Range(0, 257).Select(i => (i.ToString("X2"), "")).ToArray();
            pairs[256] = ("00", "");
            byte[] wire = Encode(pairs);
            var snapshot = new MoonContractEffectSummarySnapshot();
            Assert(snapshot.Read(wire, Enumerable.Range(0, 257).ToArray()), row);
            Assert(Summary(snapshot, 254) == "FE" && Summary(snapshot, 255) == "" && Summary(snapshot, 256) == "00", row);
            Assert(Summary(snapshot, 254, penalty: true) == "", row + ": empty penalty must remain empty");
        }

        private static void MalformedTableClearsPreviousSummaries()
        {
            const string row = "[1702-S2b-F-13] malformed string lengths, bytes and table budgets fail closed";
            byte[] badAscii = { 1, 1, 128, 0, 255 };
            byte[] emptyString = { 1, 0, 0, 255 };
            byte[] tooLong = new byte[1 + 1 + 97 + 2];
            tooLong[0] = 1;
            tooLong[1] = 97;
            Array.Fill(tooLong, (byte)'X', 2, 97);
            byte[] overBudget = new byte[1 + 11 * 97 + 2];
            overBudget[0] = 11;
            for (int i = 0; i < 11; i++)
            {
                overBudget[1 + i * 97] = 96;
                Array.Fill(overBudget, (byte)'X', 2 + i * 97, 96);
            }
            foreach (byte[] wire in new[] { badAscii, emptyString, tooLong, overBudget })
            {
                var snapshot = Loaded(("+$25 CREDITS", "QUOTA +10%"));
                Assert(!snapshot.Read(wire, new[] { 0 }), row + ": malformed trailer accepted");
                Assert(Summary(snapshot, 0) == "" && Summary(snapshot, 0, penalty: true) == "", row + ": old summaries survived");
            }
        }

        private static void ReplacementAndDisconnectLoseOldPlans()
        {
            const string row = "[1702-S2b-F-14] a new snapshot replaces config previews and disconnect clears the lobby cache";
            var snapshot = Loaded(("+$25 CREDITS", "QUOTA +10%"), ("QUOTA -15%", "-$20 CREDITS"));
            Assert(snapshot.Read(Encode(("+$90 CREDITS", "")), new[] { 0 }), row);
            Assert(Summary(snapshot, 0) == "+$90 CREDITS" && Summary(snapshot, 0, penalty: true) == "" && Summary(snapshot, 1) == "",
                row + ": replacement retained an old direction or level");
            snapshot.Clear();
            Assert(Summary(snapshot, 0) == "", row + ": next lobby inherited the previous host's plan");
        }

        private static void RevisionMovesOnlyWhenTheSummarySetChanges()
        {
            const string row = "[1955-S10] Revision moves only when the published summary set changes";
            var snapshot = new MoonContractEffectSummarySnapshot();
            int fresh = snapshot.Revision;
            byte[] first = Encode(("+$25 CREDITS", "QUOTA +10%"));
            Assert(snapshot.Read(first, new[] { 0 }), row + ": first trailer rejected");
            int published = snapshot.Revision;
            Assert(published != fresh, row + ": a new summary set did not move Revision");
            Assert(snapshot.Read(first, new[] { 0 }), row + ": repeated trailer rejected");
            Assert(snapshot.Revision == published, row + ": an identical summary set moved Revision");
            Assert(snapshot.Read(Encode(("+$90 CREDITS", "QUOTA +10%")), new[] { 0 }), row + ": changed trailer rejected");
            int changed = snapshot.Revision;
            Assert(changed != published, row + ": a changed summary set did not move Revision");
            // Clear() does not return Revision to its fresh value; it moves it once because it drops published entries.
            snapshot.Clear();
            Assert(snapshot.Revision != changed && snapshot.Revision != fresh, row + ": clearing published entries must move Revision, not reset it");
            int cleared = snapshot.Revision;
            snapshot.Clear();
            Assert(snapshot.Revision == cleared, row + ": clearing an empty snapshot moved Revision");
        }

        private static MoonContractEffectSummarySnapshot Loaded(params (string Reward, string Penalty)[] pairs)
        {
            var snapshot = new MoonContractEffectSummarySnapshot();
            Assert(snapshot.Read(Encode(pairs), Enumerable.Range(0, pairs.Length).ToArray()), "summary fixture rejected");
            return snapshot;
        }

        private static byte[] Encode(params (string Reward, string Penalty)[] pairs)
        {
            var snapshot = new MoonContractEffectSummarySnapshot();
            snapshot.BeginWrite(pairs.Length);
            for (int i = 0; i < pairs.Length; i++)
            {
                snapshot.SetSummary(i, ContractEffectDirection.Reward, pairs[i].Reward);
                snapshot.SetSummary(i, ContractEffectDirection.Penalty, pairs[i].Penalty);
            }
            var wire = new byte[snapshot.WireLength];
            snapshot.Write(wire);
            return wire;
        }

        private static string Summary(MoonContractEffectSummarySnapshot snapshot, int level, bool penalty = false)
        {
            Assert(snapshot.TryGetRemoteSummary(true, level,
                penalty ? ContractEffectDirection.Penalty : ContractEffectDirection.Reward, out string result),
                "A client without a host summary must not fall through to its own config.");
            return result;
        }
    }
}
