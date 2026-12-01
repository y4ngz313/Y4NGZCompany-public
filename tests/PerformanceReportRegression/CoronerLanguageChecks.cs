using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using static Checks;

namespace PerformanceReportRegression
{
    internal static partial class Program
    {
        private static readonly PerformanceReportNoteEntry[] CoronerDeathFact =
        {
            new PerformanceReportNoteEntry("> Died to Bracken inside.", 0, PerformanceReportNoteEntry.SurvivalFactPriority),
        };

        private const string CoronerActBlock = "> Piloted the cart 2m 37s (12 XP)";

        // As the report reads a slot: the captured text with its "Notes:" heading stripped.
        private static IReadOnlyList<string> ComposeCapturedSlot(
            IEnumerable<PerformanceReportNoteEntry> company, string companyBlock, string capturedSlot)
        {
            return ComposeFont10(0, company, companyBlock, PerformanceReportNoteSlots.StripHudHeader(capturedSlot));
        }

        // Coroner writes a dead player's slot as "<heading> \n* <cause>\n" in the player's language.
        // The cause is the one cause line whatever the language, ahead of the XP lines, and Company's
        // own death fact is not shown. A heading Coroner does not ship keeps Company's death fact.
        // A living player's slot holding exactly one bullet is Coroner's joke: kept as the last line
        // under one or two lines of ours, dropped under three, and never taken from a vanilla award,
        // an XP row, a second row or a dead player's own bullet.
        private static void ReadsCoronersCauseAndJokeInAnyLanguage()
        {
            PerformanceReportXpLedger.Clear();
            RecordGoldenLedger(0);

            string[] causes =
            {
                "Cause of Death: \n* Mauled by a Bracken.\n",
                "Todesursache: \n* Zerrissen worden.\n",
                "Причина смерти: \n* Укушен.\n",
                "死因: \n* 被咬了\n",
                "Causa de la muerte: \n* Mordido.\n",
            };
            string[] shown = { "Mauled by a Bracken.", "Zerrissen worden.", "Укушен.", "被咬了", "Mordido." };
            for (int i = 0; i < causes.Length; i++)
            {
                AssertNotes(ComposeCapturedSlot(CoronerDeathFact, "", causes[i]),
                    "Notes:", shown[i], "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            }

            AssertNotes(ComposeCapturedSlot(CoronerDeathFact, "", "Doodsursache-x: \n* Mauled.\n"),
                "Notes:", "Died to Bracken inside", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            AssertNotes(ComposeCapturedSlot(CoronerDeathFact, "", "* Todesursache: Zerrissen worden."),
                "Notes:", "Zerrissen worden.", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            PerformanceReportXpLedger.Clear();

            // One line of ours (the act line): the joke is the last line.
            AssertNotes(ComposeCapturedSlot(null, CoronerActBlock, "Notes: \n* Had the most fun.\n"),
                "Notes:", "Piloted the cart 2m 37s", "Had the most fun.");
            // Rich text is stripped from the kept joke.
            AssertNotes(ComposeCapturedSlot(null, CoronerActBlock, "Notes: \n* <i>Had the <b>most</b> fun.</i>\n"),
                "Notes:", "Piloted the cart 2m 37s", "Had the most fun.");

            // Two lines of ours, under another language's Notes heading.
            RecordLedger(0, 0, ("scrap.delivered", "Delivered 283 scrap", 71), ("survival", "Survived the shift", 27));
            AssertNotes(ComposeCapturedSlot(null, "", "Anmerkungen: \n* Hat Spaß gehabt.\n"),
                "Notes:", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP", "Hat Spaß gehabt.");

            // Three lines of ours leave no room: the joke is dropped, and the slot with no
            // line of ours keeps its text.
            RecordGoldenLedger(0);
            AssertNotes(ComposeCapturedSlot(null, "", "Notes: \n* Had the most fun.\n"),
                "Notes:", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP", "Killed 1 snipjack: 24 XP");
            PerformanceReportXpLedger.Clear();
            Assert(ComposeCapturedSlot(null, "", "Notes: \n* Had the most fun.\n").Count == 0,
                "A joke alone, with no line of ours, leaves the slot's text to the caller.");

            // Not a joke: a vanilla award, an XP-shaped row, two rows.
            AssertNotes(ComposeCapturedSlot(null, CoronerActBlock, "Notes: \n* The laziest employee.\n"),
                "Notes:", "Piloted the cart 2m 37s");
            AssertNotes(ComposeCapturedSlot(null, CoronerActBlock, "Notes: \n* Restored the breaker box (35 XP)\n"),
                "Notes:", "Piloted the cart 2m 37s");
            Assert(ComposeCapturedSlot(null, "", "Notes: \n* Restored the breaker box (35 XP)\n").Count == 0,
                "An XP-shaped row alone is neither a joke nor a line of ours.");
            AssertNotes(ComposeCapturedSlot(null, CoronerActBlock, "Notes: \n* Had the most fun.\n* Twice.\n"),
                "Notes:", "Piloted the cart 2m 37s");

            // A dead player's single bullet with no heading (Coroner appends the cause): Company's
            // death fact shows and the bullet is not kept.
            AssertNotes(ComposeCapturedSlot(CoronerDeathFact, "", "Notes: \n* Mauled.\n"),
                "Notes:", "Died to Bracken inside");
        }
    }
}
