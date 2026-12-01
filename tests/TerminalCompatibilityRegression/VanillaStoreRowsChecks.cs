using System;
using Y4NGZCompany.Core.Compat;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1904 S6: LethalCCTV's LoadNewNode pass over the vanilla STORE screen. The Bodycam row goes
    /// exactly while LethalCCTV has removed OpenBodyCams' buy entry, an owned CCTV Terminal reads
    /// as owned instead of its price, and every other byte stays as DawnLib or another mod wrote it.
    /// </summary>
    internal static class VanillaStoreRowsChecks
    {
        // LoadNewNode's screen for darmuh's 0_StoreHub after DawnLib's rebuild, as captured live (#1878).
        private const string DawnScreen = "\n\n\n" + VanillaUpgradesCommandChecks.StoreHubText;
        private const string DawnBodycam = "* Bodycam    //    Price: $200\n";
        private const string DawnCctv = "* CCTV Terminal    //    Price: $200\n";

        // Another mod's store rewrite: CRLF, its own spacing and sale suffix, third-party rows around ours.
        private const string ForeignBefore = "\r\n\r\n\r\nWelcome to the Company store.\r\n\r\n* Flashlight  //  Price: $15\r\n\r\n"
            + "SHIP UPGRADES:\r\n* Loud horn  //  Price: $100\r\n* Lantern Rack  //  Price: $75\r\n";
        private const string ForeignBodycam = "* BODYCAM  //  Price: $180   (10% OFF!)\r\n";
        private const string ForeignAfter = "* Hull Plating  //  Price: $640\r\n* CCTV Terminal  //  Price: $180   (10% OFF!)\r\n\r\n"
            + "The selection of ship decor rotates per-quota.\r\n------------------------------\r\n\r\nGreen suit  //  Price: $60\r\n";
        private const string ForeignScreen = ForeignBefore + ForeignBodycam + ForeignAfter;

        internal static void Run()
        {
            BlockedBodycamRowRemoved();
            UnblockedStoreUnchanged();
            ForeignStoreLosesOnlyBodycam();
            OwnedCctvTerminalReadsInstalled();
            OtherPagesUntouched();
            SecondPassChangesNothing();
            SimilarNamesAndOtherStatusesUntouched();
            Console.WriteLine("Vanilla store rows regression checks passed (7 rows).");
        }

        private static void BlockedBodycamRowRemoved()
        {
            const string row = "[1904-S6-R1 BlockedBodycamRowRemoved]";
            Assert(Occurrences(DawnScreen, DawnBodycam) == 1, row + " The live store fixture must list the Bodycam row once.");
            string text = VanillaStoreRows.Apply(DawnScreen, hideBodycam: true, cctvTerminalOwned: false);
            string expected = DawnScreen.Remove(DawnScreen.IndexOf(DawnBodycam, StringComparison.Ordinal), DawnBodycam.Length);
            Assert(text == expected, row + " While `buy bodycam` is blocked only the Bodycam row and its line break may go:\n" + text);
            Assert(text.IndexOf("Bodycam", StringComparison.OrdinalIgnoreCase) < 0, row + " The Bodycam row is still listed:\n" + text);
        }

        private static void UnblockedStoreUnchanged()
        {
            const string row = "[1904-S6-R2 UnblockedStoreUnchanged]";
            string text = VanillaStoreRows.Apply(DawnScreen, hideBodycam: false, cctvTerminalOwned: false);
            Assert(string.Equals(text, DawnScreen, StringComparison.Ordinal),
                row + " Without the block or ownership the store must stay exactly as written:\n" + text);
            text = VanillaStoreRows.Apply(ForeignScreen, hideBodycam: false, cctvTerminalOwned: false);
            Assert(string.Equals(text, ForeignScreen, StringComparison.Ordinal),
                row + " Without the block another mod's store must stay exactly as written:\n" + text);
            text = VanillaStoreRows.Apply(ForeignScreen, hideBodycam: false, cctvTerminalOwned: true);
            Assert(text.IndexOf(ForeignBodycam, StringComparison.Ordinal) >= 0,
                row + " Without the block the Bodycam row must stay beside an owned CCTV Terminal:\n" + text);
        }

        private static void ForeignStoreLosesOnlyBodycam()
        {
            const string row = "[1904-S6-R3 ForeignStoreLosesOnlyBodycam]";
            string text = VanillaStoreRows.Apply(ForeignScreen, hideBodycam: true, cctvTerminalOwned: false);
            Assert(text == ForeignBefore + ForeignAfter, row + " Only the BODYCAM row and its CRLF may go from another mod's store:\n" + text);

            const string bodycams = "  Bodycams//Price: $200\r\n";
            text = VanillaStoreRows.Apply(ForeignBefore + bodycams + ForeignAfter, hideBodycam: true, cctvTerminalOwned: false);
            Assert(text == ForeignBefore + ForeignAfter, row + " A starless 'Bodycams' row must go too:\n" + text);

            const string lastLine = "SHIP UPGRADES:\n* Teleporter  //  Price: $375\n";
            text = VanillaStoreRows.Apply(lastLine + "* Bodycam  //  Price: $200", hideBodycam: true, cctvTerminalOwned: false);
            Assert(text == lastLine, row + " A Bodycam row on the last line, without a line break, must go:\n" + text);
        }

        private static void OwnedCctvTerminalReadsInstalled()
        {
            const string row = "[1904-S6-R4 OwnedCctvTerminalReadsInstalled]";
            string text = VanillaStoreRows.Apply(DawnScreen, hideBodycam: false, cctvTerminalOwned: true);
            string expected = DawnScreen.Replace(DawnCctv, "* CCTV Terminal    //    " + VanillaStoreRows.OwnedStatus + "\n");
            Assert(expected != DawnScreen && text == expected, row + " An owned CCTV Terminal must read " + VanillaStoreRows.OwnedStatus + " with DawnLib's spacing:\n" + text);

            text = VanillaStoreRows.Apply(ForeignScreen, hideBodycam: false, cctvTerminalOwned: true);
            expected = ForeignScreen.Replace("* CCTV Terminal  //  Price: $180   (10% OFF!)\r\n", "* CCTV Terminal  //  " + VanillaStoreRows.OwnedStatus + "\r\n");
            Assert(expected != ForeignScreen && text == expected, row + " The sale price and suffix must go, the mod's spacing and CRLF stay:\n" + text);

            const string tabbed = "SHIP UPGRADES:\n*\tcctv  TERMINAL\t//\tprice: $200\n";
            text = VanillaStoreRows.Apply(tabbed, hideBodycam: false, cctvTerminalOwned: true);
            Assert(text == "SHIP UPGRADES:\n*\tcctv  TERMINAL\t//\t" + VanillaStoreRows.OwnedStatus + "\n",
                row + " Name and price must match in any case and spacing:\n" + text);

            text = VanillaStoreRows.Apply(DawnScreen, hideBodycam: true, cctvTerminalOwned: false);
            Assert(text.IndexOf(DawnCctv, StringComparison.Ordinal) >= 0, row + " An unowned CCTV Terminal must keep its price:\n" + text);
        }

        private static void OtherPagesUntouched()
        {
            const string row = "[1904-S6-R5 OtherPagesUntouched]";
            string[] pages =
            {
                "\n\n\n>BODYCAM\n* Bodycam    //    Price: $200\n" + DawnCctv,
                "\n\nThe store lists SHIP UPGRADES too.\n* Bodycam    //    Price: $200\n" + DawnCctv,
            };
            foreach (string page in pages)
            {
                string text = VanillaStoreRows.Apply(page, hideBodycam: true, cctvTerminalOwned: true);
                Assert(ReferenceEquals(text, page), row + " A page without a SHIP UPGRADES heading line must stay as written:\n" + text);
            }

            const string indented = "  ship upgrades:\n* Bodycam    //    Price: $200\n";
            string store = VanillaStoreRows.Apply(indented, hideBodycam: true, cctvTerminalOwned: false);
            Assert(store == "  ship upgrades:\n", row + " An indented heading in any case is still the store:\n" + store);
        }

        private static void SecondPassChangesNothing()
        {
            const string row = "[1904-S6-R6 SecondPassChangesNothing]";
            foreach (string screen in new[] { DawnScreen, ForeignScreen })
            {
                string once = VanillaStoreRows.Apply(screen, hideBodycam: true, cctvTerminalOwned: true);
                Assert(once != screen, row + " The first pass must change the store.");
                Assert(once.IndexOf("Price: $", StringComparison.Ordinal) >= 0 && once.IndexOf("Bodycam", StringComparison.OrdinalIgnoreCase) < 0,
                    row + " The first pass must leave the other prices and no Bodycam row:\n" + once);
                string twice = VanillaStoreRows.Apply(once, hideBodycam: true, cctvTerminalOwned: true);
                Assert(ReferenceEquals(twice, once), row + " A second pass must return the same text:\n" + twice);
            }
        }

        private static void SimilarNamesAndOtherStatusesUntouched()
        {
            const string row = "[1904-S6-R7 SimilarNamesAndOtherStatusesUntouched]";
            const string others = "* Bodycam Mount    //    Price: $90\n* CCTV Terminal Mk2    //    Price: $400\n"
                + "* Wider Ship    //    INSTALLED\n* CCTV Terminal    //    Type UPGRADES\nBodycam poster  //  Price: $50\n";
            const string page = "SHIP UPGRADES:\n" + others;
            string text = VanillaStoreRows.Apply(page, hideBodycam: true, cctvTerminalOwned: true);
            Assert(ReferenceEquals(text, page), row + " Rows that only resemble ours, or show no price, must stay as written:\n" + text);

            text = VanillaStoreRows.Apply(page + DawnBodycam + DawnCctv, hideBodycam: true, cctvTerminalOwned: true);
            Assert(text == page + "* CCTV Terminal    //    " + VanillaStoreRows.OwnedStatus + "\n",
                row + " Beside them only our own rows may change:\n" + text);
        }

        private static int Occurrences(string source, string fragment)
        {
            int count = 0;
            for (int at = source.IndexOf(fragment, StringComparison.Ordinal); at >= 0; at = source.IndexOf(fragment, at + fragment.Length, StringComparison.Ordinal))
                count++;
            return count;
        }
    }
}
