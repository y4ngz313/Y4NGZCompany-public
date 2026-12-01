using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using static Checks;

namespace PerformanceReportRegression
{
    internal static partial class Program
    {
        // The eight-row preview: as many rows as the HUD has slots, up to eight, the four rows of the other variants
        // first and the local slot carrying the ledger; the four rows past them compose as their names say. The two
        // other variants keep four rows on a HUD with eight slots.
        private static void PreviewEightRowsFillEverySlotOnce()
        {
            PerformanceReportPreviewSample eight = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.EightRows, slotCount: 8, localSlot: 2, localName: "Lawson");
            PerformanceReportPreviewSample five = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.FiveCells, slotCount: 8, localSlot: 2, localName: "Lawson");

            Assert(eight.Rows.Count == 8, $"PE1: eight player slots must give the eight-row sample eight rows, got {eight.Rows.Count}.");
            var slots = new HashSet<int>();
            foreach (PerformanceReportPreviewRow row in eight.Rows)
                Assert(slots.Add(row.Slot) && row.Slot >= 0 && row.Slot < 8, $"PE2: every eight-row sample row needs its own slot 0-7, got {row.Slot} twice or out of range.");
            Assert(eight.XpSlot == 2 && eight.Rows[2].Name == "Lawson" && eight.Rows[2].HasLedger,
                "PE3: the local slot must carry the ledger under the local name among the eight rows.");
            for (int i = 0; i < PerformanceReportPreviewSample.MaxRows; i++)
            {
                Assert(eight.Rows[i].Name == five.Rows[i].Name && eight.Rows[i].VanillaNotes == five.Rows[i].VanillaNotes
                       && eight.Rows[i].CompanyNote == five.Rows[i].CompanyNote,
                    $"PE4: row {i} of the eight-row sample must be the four-row sample's row {i}.");
            }

            PerformanceReportPreviewSample farLocal = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.EightRows, slotCount: 8, localSlot: 6, localName: "Lawson");
            Assert(farLocal.XpSlot == 6 && farLocal.Rows[6].Name == "Lawson" && farLocal.Rows[6].HasLedger,
                "PE5: a local slot past the fourth must still carry the ledger.");

            PerformanceReportPreviewSample fiveSlots = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.EightRows, slotCount: 5, localSlot: 0, localName: "Lawson");
            Assert(fiveSlots.Rows.Count == 5, $"PE6: five player slots must give the eight-row sample five rows, got {fiveSlots.Rows.Count}.");

            foreach (PerformanceReportPreviewVariant variant in new[] { PerformanceReportPreviewVariant.SixCells, PerformanceReportPreviewVariant.FiveCells })
            {
                int rows = PerformanceReportPreviewSample.Build(variant, slotCount: 8, localSlot: 0, localName: "Lawson").Rows.Count;
                Assert(rows == PerformanceReportPreviewSample.MaxRows, $"PE7: the {variant} sample must keep four rows on an eight-slot HUD, got {rows}.");
            }

            // Rows 4-7 as the report composes them at the shipped slot.
            PerformanceReportXpLedger.Clear();
            string[] blocks = eight.BuildPlayerNotes(8);
            Func<PerformanceReportPreviewRow, IReadOnlyList<string>> notesOf = row =>
            {
                if (row.HasLedger)
                    Assert(PerformanceReportXpLedger.RecordSources(row.Slot, row.SourceKeys, row.SourceLabels, row.SourceAmounts, row.SourceTotal),
                        $"PE8: the ledger of sample row {row.Slot} must be a snapshot the real ledger accepts.");
                return ComposeFont10(row.Slot, row.XpNoteCandidates, blocks[row.Slot], PerformanceReportNoteSlots.StripHudHeader(row.VanillaNotes));
            };
            AssertNotes(notesOf(eight.Rows[4]), "Notes:", "Hat die Landmine für einen Teller gehalten.", "$64 scrap delivered");
            AssertNotes(notesOf(eight.Rows[5]), "Notes:", "$58 scrap delivered", "Waved at the turret.");
            AssertNotes(notesOf(eight.Rows[6]), "Notes:", "$312 scrap found: 60 XP", "2 hostiles killed: 24 XP", "6m 40s inside: 12 XP");
            AssertNotes(notesOf(eight.Rows[7]), "Notes:", "Opened 4 locked doors");
            Assert(eight.Rows[4].State == PerformanceReportPreviewPlayerState.Dead && eight.PlayersDead == 3,
                "PE9: the German cause row must be a dead crew member, so DEATHS counts three of the eight rows.");
            PerformanceReportXpLedger.Clear();
        }
    }
}
