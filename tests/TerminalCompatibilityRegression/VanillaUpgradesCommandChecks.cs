using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1760 W18-A: ship upgrades on the vanilla terminal. The command registers its words on the
    /// shared keyword list, parses full titles over vanilla's nouns, renders from the host's rows
    /// and buys through the purchase seam only on CONFIRM; with the custom terminal on, its words
    /// open SHIP UPGRADES. Titles, levels and level names come from the shipped catalogue.
    /// </summary>
    internal static class VanillaUpgradesCommandChecks
    {
        private const string HelpText = ">MOONS\nTo see the list of moons the autopilot can route to.\n\n"
            + ">STORE\nTo see the company store's selection of useful items.\n\n"
            + ">OTHER\nTo see the list of other commands\n\n\n";

        private const string StoreText = "Welcome to the Company store. \nUse words BUY and INFO on any item. \n"
            + "Order tools in bulk by typing a number.\n____________________________\n\n\n"
            + "* Flashlight  //  Price: $15\n\n"
            + "SHIP UPGRADES:\n* Loud horn    //    Price: $100\n* Signal Translator    //    Price: $255\n"
            + "* Teleporter    //    Price: $375\n* Inverse Teleporter    //    Price: $425\n\n"
            + "The selection of ship decor rotates per-quota. Be sure to check back next week:\n"
            + "------------------------------\n\nGreen suit  //  Price: $60\n\n";

        internal static void Run()
        {
            SecondStartKeepsOneOfEach();
            UpgradesWordOwnership();
            FullTitleParseWinsOverVanillaNouns();
            ClientConfirmBuysOnceWithoutTouchingCredits();
            PageWaitsForHostHidesMissingModsAndShowsLocks();
            CustomTerminalRoutesToThePage();
            StoreRowsInsideShipUpgradesBlock();
            MissingModUpgradeNotListed();
            OwnedWordingMatchesUpgradesPage();
            SecondLoadAddsNothing();
            ForeignRowsKept();
            NoHostStateFallsBackToPointer();
            CustomTerminalOnStoreUnchanged();
            ListedTitlesBuyable();
            StoreHubNodeGetsRows();
            StoreHubNoHostStatePointer();
            OtherPagesUntouched();
            RowsSurviveDawnLibRebuild();
            ScreenPassIdempotent();
            ScreenPassSkipsOtherPages();
            CarriedHeadingNotAStorePage();
            HostConfirmShowsVerdictOnce();
            DestroyedResultNodeReplaced();
            WrapCounterMatchesVanillaMeasure();
            DefaultPageFitsVanillaScreen();
            EveryRowStartsOnScreen();
            DestroyedRequestNodeReplaced();
            DestroyedPageNodeReplaced();
            Console.WriteLine("Vanilla upgrades command regression checks passed (28 rows).");
        }

        private static void SecondStartKeepsOneOfEach()
        {
            const string row = "[1760-W18A-01] second Terminal.Start keeps one upgrades keyword, one noun per upgrade and one buy compatible noun per upgrade, rebound to the newest terminal";
            FakeHost host = OfferingEverything();
            foreach (bool vanillaWord in new[] { true, false })
            {
                Vanilla vanilla = VanillaKeywords(vanillaWord);
                var first = new Terminal { terminalNodes = vanilla.List };
                var second = new Terminal { terminalNodes = vanilla.List };
                VanillaUpgradesCommand.Register(first, host);
                VanillaUpgradesCommand.Register(second, host);
                VanillaUpgradesCommand.Register(second, host);
                string subject = row + (vanillaWord ? " (vanilla 'upgrades')" : " (no vanilla 'upgrades')");

                TerminalKeyword[] upgrades = Words(vanilla.List, "upgrades");
                Assert(upgrades.Length == 1, subject + ": " + upgrades.Length + " 'upgrades' keywords.");
                Assert(!vanillaWord || ReferenceEquals(upgrades[0], vanilla.Upgrades),
                    subject + ": vanilla's keyword was replaced instead of repointed.");
                AssertRenderedOnlyBy(second, first, host, upgrades[0].specialKeywordResult, "SHIP UPGRADES", subject + ": 'upgrades'");

                foreach (ShipUpgradeDefinition definition in ShipUpgradeCatalog.All)
                {
                    string word = VanillaUpgradesCommand.Normalize(definition.Title);
                    TerminalKeyword[] nouns = Words(vanilla.List, word);
                    Assert(nouns.Length == 1, subject + ": " + nouns.Length + " '" + word + "' nouns.");
                    Assert(ReferenceEquals(nouns[0].defaultVerb, vanilla.Buy) && !nouns[0].isVerb && nouns[0].specialKeywordResult == null,
                        subject + ": '" + word + "' is not a buy noun.");

                    CompatibleNoun[] options = vanilla.Buy.compatibleNouns.Where(option => option.noun != null && option.noun.word == word).ToArray();
                    Assert(options.Length == 1 && ReferenceEquals(options[0].noun, nouns[0]),
                        subject + ": " + options.Length + " buy compatible nouns for '" + word + "'.");
                    AssertRenderedOnlyBy(second, first, host, options[0].result, definition.Title, subject + ": 'buy " + word + "'");
                }

                // Vanilla strips punctuation from what is typed, so a noun word with punctuation never matches.
                TerminalKeyword punctuated = vanilla.List.allKeywords.FirstOrDefault(keyword => keyword != null && keyword.name != null
                    && keyword.name.StartsWith(VanillaUpgradesCommand.NounNamePrefix, StringComparison.Ordinal)
                    && keyword.word.Any(char.IsPunctuation));
                Assert(punctuated == null, subject + ": the noun word '" + (punctuated != null ? punctuated.word : null) + "' keeps punctuation vanilla's parse removes.");

                Assert(vanilla.Buy.compatibleNouns.Length == 2 + ShipUpgradeCatalog.All.Count,
                    subject + ": the buy verb holds " + vanilla.Buy.compatibleNouns.Length + " nouns.");
            }
        }

        private static void UpgradesWordOwnership()
        {
            const string row = "[1760-W18A-02] vanilla upgrades keyword (ShipCosmeticsList) is repointed to our page; a foreign upgrades keyword is left alone and logged once";
            FakeHost host = OfferingEverything();

            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);
            Assert(VanillaUpgradesCommand.IsPageNode(vanilla.Upgrades.specialKeywordResult)
                && Words(vanilla.List, "upgrades").Length == 1, row + ": vanilla's 'upgrades' still prints ShipCosmeticsList.");
            Assert(PostProcess(terminal, host, vanilla.HelpPage) == HelpText + "\n>UPGRADES\nTo see the ship upgrades and buy them.\n",
                row + ": HELP does not name UPGRADES once while the word is ours.");
            AssertContains(PostProcess(terminal, new FakeHost(), vanilla.StorePage),
                "* Inverse Teleporter    //    Price: $425\n* More ship upgrades    //    Type UPGRADES\n\nThe selection",
                row + ": STORE while the word is ours");

            Vanilla rival = VanillaKeywords(withUpgrades: false);
            var rivalPage = new TerminalNode { name = "RivalUpgradesPage", displayText = "RIVAL" };
            var rivalWord = new TerminalKeyword { name = "RivalUpgrades", word = "upgrades", specialKeywordResult = rivalPage };
            rival.List.allKeywords = rival.List.allKeywords.Append(rivalWord).ToArray();
            const string rivalMessage = "'upgrades' is owned by terminal keyword 'RivalUpgrades'";
            int before = Logged(rivalMessage);
            var a = new Terminal { terminalNodes = rival.List };
            var b = new Terminal { terminalNodes = rival.List };
            VanillaUpgradesCommand.Register(a, host);
            VanillaUpgradesCommand.Register(b, host);
            Assert(ReferenceEquals(rivalWord.specialKeywordResult, rivalPage) && Words(rival.List, "upgrades").Length == 1,
                row + ": the foreign 'upgrades' keyword was changed or joined by ours.");
            Assert(Logged(rivalMessage) - before == 1, row + ": the foreign owner was logged " + (Logged(rivalMessage) - before) + " times.");
            Assert(VanillaUpgradesCommand.IsOwnNode(Parse(b, host, "buy wider ship", Terminal.UnknownWordNode)),
                row + ": 'buy wider ship' stopped working while 'upgrades' is foreign.");
            Assert(PostProcess(b, host, rival.HelpPage) == HelpText, row + ": HELP advertised UPGRADES while another keyword owns it.");
            AssertContains(PostProcess(b, new FakeHost(), rival.StorePage), "* More ship upgrades    //    Type BUY and the upgrade name\n",
                row + ": STORE while the word is foreign");

            Vanilla app = VanillaKeywords(withUpgrades: true);
            const string appMessage = "'upgrades' is owned by an Interactive Terminal API application";
            host.Applications.Add("upgrades");
            try
            {
                int appBefore = Logged(appMessage);
                VanillaUpgradesCommand.Register(new Terminal { terminalNodes = app.List }, host);
                VanillaUpgradesCommand.Register(new Terminal { terminalNodes = app.List }, host);
                Assert(ReferenceEquals(app.Upgrades.specialKeywordResult, app.CosmeticsList),
                    row + ": vanilla's keyword was repointed while an Interactive Terminal API application owns 'upgrades'.");
                Assert(Logged(appMessage) - appBefore == 1, row + ": the application owner was logged " + (Logged(appMessage) - appBefore) + " times.");
            }
            finally
            {
                host.Applications.Clear();
            }
        }

        private static void FullTitleParseWinsOverVanillaNouns()
        {
            const string row = "[1760-W18A-03] full-title parse wins over vanilla nouns";
            FakeHost host = OfferingEverything();
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);
            // What vanilla's word-prefix parse answers for these sentences.
            TerminalNode shipCameras = BuyNoun(vanilla, ShipUpgradeId.ShipCameras).result;
            TerminalNode paintJobs = BuyNoun(vanilla, ShipUpgradeId.PaintJobs).result;

            ExpectRequest(terminal, host, "buy flashlight shelf", vanilla.BuyFlashlight, "FLASHLIGHT SHELF.", row);
            ExpectRequest(terminal, host, "buy surge guard", vanilla.BuySurvivalKit, "SURGE GUARD.", row);
            ExpectRequest(terminal, host, "buy 2-story ship", shipCameras, "2-STORY SHIP.", row);
            ExpectRequest(terminal, host, "buy two-story ship", shipCameras, "2-STORY SHIP.", row);
            ExpectRequest(terminal, host, "buy paint jobs 3", paintJobs, "PAINT JOBS (Deep Navy).", row);
            ExpectRequest(terminal, host, "buy paint jobs deep navy", paintJobs, "PAINT JOBS (Deep Navy).", row);
            // Vanilla's prefix parse sees 'buy 2-story' and 'buy 2story' as '2story': the noun must start with it.
            CompatibleNoun twoStory = vanilla.Buy.compatibleNouns.FirstOrDefault(option => option.noun != null
                && option.noun.word.StartsWith("2story", StringComparison.Ordinal));
            Assert(twoStory != null, row + ": no buy noun is reachable by the punctuation-stripped '2story'.");
            ExpectRequest(terminal, host, "buy 2story", twoStory.result, "2-STORY SHIP.", row);
            Assert(ReferenceEquals(Parse(terminal, host, "buy flashlight", vanilla.BuyFlashlight), vanilla.BuyFlashlight),
                row + ": 'buy flashlight' no longer buys vanilla's flashlight.");
        }

        private static void ClientConfirmBuysOnceWithoutTouchingCredits()
        {
            const string row = "[1760-W18A-04] confirm on a client calls purchase once with the armed (id, level), shows the request-sent text, and leaves terminal.groupCredits unchanged";
            FakeHost host = OfferingEverything();
            host.Server = false;
            host.PurchaseText = "Purchase request sent for WIDER SHIP.";
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            var terminal = new Terminal { terminalNodes = vanilla.List, groupCredits = 900 };
            VanillaUpgradesCommand.Register(terminal, host);

            TerminalNode request = Load(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode));
            Assert(request.overrideOptions, row + ": the request does not take CONFIRM or DENY.");
            AssertContains(request.displayText, "You have requested to install WIDER SHIP.\nTotal cost: $500.", row + ": request");
            TerminalNode confirm = Option(request, "confirm");
            Assert(confirm.buyItemIndex == -1 && confirm.buyRerouteToMoon == -1 && confirm.shipUnlockableID == -1
                && confirm.buyVehicleIndex == -1 && confirm.itemCost == 0,
                row + ": the confirm node carries a vanilla buy field, so vanilla would price or debit it.");

            TerminalNode shown = Load(terminal, host, confirm);
            Assert(host.Purchases.Count == 1 && host.Purchases[0].Id == ShipUpgradeId.WiderShip && host.Purchases[0].Level == 1
                && ReferenceEquals(host.Purchases[0].Terminal, terminal),
                row + ": CONFIRM made " + host.Purchases.Count + " purchase calls, not one for WIDER SHIP level 1.");
            Assert(!ReferenceEquals(shown, confirm)
                && shown.displayText == "Purchase request sent for WIDER SHIP.\nThe result appears on your HUD.\n\n",
                row + ": the client verdict text\n" + shown.displayText);
            Assert(terminal.groupCredits == 900, row + ": the client changed credits to " + terminal.groupCredits + ".");

            shown = Load(terminal, host, confirm);
            Assert(host.Purchases.Count == 1, row + ": a second CONFIRM without a new request purchased again.");
            AssertContains(shown.displayText, "No upgrade selected.", row + ": second CONFIRM");

            request = Load(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode));
            Load(terminal, host, Option(request, "deny"));
            Load(terminal, host, confirm);
            Assert(host.Purchases.Count == 1, row + ": CONFIRM after DENY purchased.");
            Assert(terminal.groupCredits == 900, row + ": credits changed to " + terminal.groupCredits + ".");
        }

        private static void PageWaitsForHostHidesMissingModsAndShowsLocks()
        {
            const string row = "[1760-W18A-05] page shows Awaiting host data before host state, hides upgrades whose mod is missing, and shows LOCKED with its reason (after the last row, naming the upgrade, #1904)";
            FakeHost host = OfferingEverything();
            host.Missing.Add(ShipUpgradeId.ShipCameras);
            host.HostState = false;
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);
            TerminalNode page = vanilla.Upgrades.specialKeywordResult;

            string waiting = Load(terminal, host, page).displayText;
            AssertContains(waiting, "Awaiting host data. Try again in a moment.", row + ": before host state");
            AssertNotContains(waiting, "* ", row + ": before host state");

            host.HostState = true;
            host.Rows.RemoveAll(entry => entry.Id == ShipUpgradeId.Turret || entry.Id == ShipUpgradeId.BatteryShield);
            host.Rows.Add(Row(ShipUpgradeId.Turret, 0, 900, ShipUpgradePurchaseResult.NotInOrbit,
                "TURRET can only be purchased while the ship is in orbit."));
            host.Rows.Add(Row(ShipUpgradeId.BatteryShield, 0, 400, ShipUpgradePurchaseResult.NotAvailable,
                "BATTERY SHIELD is already installed or at maximum level."));
            string listed = Load(terminal, host, page).displayText;
            AssertContains(listed, "* WIDER SHIP  //  Price: $500\n", row + ": an available row");
            AssertNotContains(listed, "SHIP CAMERAS", row + ": an upgrade whose mod is missing");
            AssertContains(listed, "* TURRET  //  LOCKED\n", row + ": a locked row");
            AssertContains(listed, "* BATTERY SHIELD  //  LOCKED\n\n", row + ": a NotAvailable row below max level, last, then the details");
            AssertContains(listed, "\nTURRET can only be purchased while the ship is in orbit.\nBATTERY SHIELD: Not available yet.\n\n",
                row + ": the lock reasons after the last row, in row order, each naming its upgrade once");
            AssertNotContains(listed, "already installed", row + ": a NotAvailable row below max level");
            Assert(Words(vanilla.List, "ship cameras").Length == 0, row + ": an upgrade whose mod is missing got a buy noun.");
            Assert(ReferenceEquals(Parse(terminal, host, "buy ship cameras", Terminal.UnknownWordNode), Terminal.UnknownWordNode),
                row + ": 'buy ship cameras' reached an upgrade whose mod is missing.");
        }

        private static void CustomTerminalRoutesToThePage()
        {
            const string row = "[1760-W18A-06] custom terminal on: a request node or full-title match resolves to the page node, and the confirm node is never redirected";
            FakeHost host = OfferingEverything();
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);
            TerminalNode page = vanilla.Upgrades.specialKeywordResult;
            TerminalNode widerShip = BuyNoun(vanilla, ShipUpgradeId.WiderShip).result;

            // A prompt opened while the switch was off keeps its CONFIRM after it is turned on.
            TerminalNode request = Load(terminal, host, Parse(terminal, host, "buy wider ship", widerShip));
            TerminalNode confirm = Option(request, "confirm");
            host.Custom = true;
            try
            {
                Assert(ReferenceEquals(Parse(terminal, host, "confirm", confirm), confirm), row + ": CONFIRM on an open prompt was redirected.");
                terminal.currentNode = null;
                Assert(ReferenceEquals(Parse(terminal, host, "confirm", confirm), confirm), row + ": the confirm node was redirected.");
                Assert(ReferenceEquals(Parse(terminal, host, "buy wider", widerShip), page), row + ": a request node did not open SHIP UPGRADES.");
                Assert(ReferenceEquals(Parse(terminal, host, "buy surge guard", vanilla.BuySurvivalKit), page),
                    row + ": a full-title match did not open SHIP UPGRADES.");
                Assert(VanillaUpgradesCommand.IsPageNode(page), row + ": the custom terminal cannot tell the page node.");
                Assert(ReferenceEquals(Parse(terminal, host, "buy flashlight", vanilla.BuyFlashlight), vanilla.BuyFlashlight),
                    row + ": a vanilla item was redirected.");
                Assert(PostProcess(terminal, host, vanilla.HelpPage) == HelpText, row + ": HELP changed while the custom terminal is on.");
            }
            finally
            {
                host.Custom = false;
            }
        }

        // ---- #1878 B1: STORE rows ----

        private const string StoreRowsHead = "SHIP UPGRADES:\n* Loud horn    //    Price: $100\n* Signal Translator    //    Price: $255\n"
            + "* Teleporter    //    Price: $375\n* Inverse Teleporter    //    Price: $425\n";
        private const string StoreRowsTail = "\nThe selection of ship decor rotates per-quota.";

        private sealed class StoreFixture
        {
            internal Terminal Terminal;
            internal Vanilla Vanilla;
            internal string Text;
        }

        /// <summary>A vanilla terminal whose STORE page is <paramref name="storeText"/>, registered and post-processed once.</summary>
        private static StoreFixture LoadStore(FakeHost host, string storeText = StoreText)
        {
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            vanilla.StorePage.displayText = storeText;
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);
            return new StoreFixture { Terminal = terminal, Vanilla = vanilla, Text = PostProcess(terminal, host, vanilla.StorePage) };
        }

        private static int Occurrences(string source, string fragment)
        {
            int count = 0;
            for (int at = source.IndexOf(fragment, StringComparison.Ordinal); at >= 0; at = source.IndexOf(fragment, at + fragment.Length, StringComparison.Ordinal))
                count++;
            return count;
        }

        private static void StoreRowsInsideShipUpgradesBlock()
        {
            const string row = "[1878-B1-01 StoreRowsInsideShipUpgradesBlock] the vanilla store lists each upgrade inside SHIP UPGRADES: priced, next-level priced or LOCKED, after vanilla's rows and before the blank line";
            var host = new FakeHost();
            host.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            host.Rows.Add(Row(ShipUpgradeId.FuelEfficiency, 1, 640));
            host.Rows.Add(Row(ShipUpgradeId.Turret, 0, 900, ShipUpgradePurchaseResult.NotInOrbit, "TURRET can only be purchased while the ship is in orbit."));

            string text = LoadStore(host).Text;
            const string expected = StoreRowsHead
                + "* Wider Ship    //    Price: $500\n* Fuel Efficiency    //    Price: $640\n* Turret    //    LOCKED\n"
                + StoreRowsTail;
            AssertContains(text, expected, row + ": the block");
            AssertContains(text, "* Flashlight  //  Price: $15\n\nSHIP UPGRADES:\n", row + ": the text before the block");
            AssertNotContains(text, "More ship upgrades", row + ": the pointer line next to the rows");
            AssertNotContains(text, "can only be purchased", row + ": a lock reason line in the store");
        }

        private static void MissingModUpgradeNotListed()
        {
            const string row = "[1878-B1-02 MissingModUpgradeNotListed] an upgrade whose mod is missing is not listed in the vanilla store";
            var host = new FakeHost();
            host.Missing.Add(ShipUpgradeId.ShipCameras);
            host.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            host.Rows.Add(Row(ShipUpgradeId.ShipCameras, 0, 350));

            string text = LoadStore(host).Text;
            AssertContains(text, "* Wider Ship    //    Price: $500\n", row + ": a present upgrade");
            AssertNotContains(text, "Ship Cameras", row + ": an upgrade whose mod is missing");
        }

        private static void OwnedWordingMatchesUpgradesPage()
        {
            const string row = "[1878-B1-03 OwnedWordingMatchesUpgradesPage] an owned upgrade reads the same in the vanilla store as on the upgrades page";
            var host = new FakeHost();
            host.Rows.Add(Row(ShipUpgradeId.SurgeGuard, 1, 0));
            host.Rows.Add(Row(ShipUpgradeId.DoorCapacitor, 3, 0));
            host.Rows.Add(Row(ShipUpgradeId.FuelEfficiency, 2, 960));
            host.Rows.Add(Row(ShipUpgradeId.PaintJobs, 3, 0));

            StoreFixture store = LoadStore(host);
            string page = Load(store.Terminal, host, store.Vanilla.Upgrades.specialKeywordResult).displayText;
            AssertContains(store.Text, "* Surge Guard    //    INSTALLED\n", row + ": a one-level upgrade in the store");
            AssertContains(page, "* SURGE GUARD  //  INSTALLED\n", row + ": a one-level upgrade on the page");
            AssertContains(store.Text, "* Door Capacitor    //    Level 3/3 (max)\n", row + ": a maxed upgrade in the store");
            AssertContains(page, "* DOOR CAPACITOR  //  Level 3/3 (max)\n", row + ": a maxed upgrade on the page");
            AssertContains(store.Text, "* Fuel Efficiency    //    Price: $960\n", row + ": an upgrade below max keeps its price in the store");
            AssertContains(store.Text, "* Paint Jobs    //    Owned: Deep Navy\n", row + ": a selectable upgrade in the store");
            AssertContains(page, "* PAINT JOBS  //  Owned: Deep Navy  //  Switch: free\n", row + ": a selectable upgrade on the page");
        }

        private static void SecondLoadAddsNothing()
        {
            const string row = "[1878-B1-04 SecondLoadAddsNothing] loading the store again, or post-processing its own output, adds no row twice";
            var host = new FakeHost();
            host.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            host.Rows.Add(Row(ShipUpgradeId.SurgeGuard, 0, 500));

            StoreFixture store = LoadStore(host);
            string again = store.Text;
            VanillaUpgradesCommand.OnTextPostProcess(store.Terminal, store.Vanilla.StorePage, ref again, host);
            Assert(again == store.Text, row + ": the postfix changed its own output:\n" + again);
            Assert(PostProcess(store.Terminal, host, store.Vanilla.StorePage) == store.Text, row + ": a second load of the same page differs.");
            Assert(Occurrences(store.Text, "* Wider Ship    //    ") == 1 && Occurrences(store.Text, "* Surge Guard    //    ") == 1,
                row + ": a row is listed more than once:\n" + store.Text);

            // A row already in the block (another mod's, or ours from an earlier pass) is not added again.
            string listed = StoreText.Replace("Price: $425\n\n", "Price: $425\n* Wider Ship    //    Price: $1\n\n");
            string kept = LoadStore(host, listed).Text;
            Assert(Occurrences(kept, "* Wider Ship    //    ") == 1 && kept.Contains("* Wider Ship    //    Price: $1\n* Surge Guard    //    Price: $500\n\nThe selection"),
                row + ": a row already in the block was added again:\n" + kept);
        }

        private static void ForeignRowsKept()
        {
            const string row = "[1878-B1-05 ForeignRowsKept] rows other mods added to SHIP UPGRADES: stay, and the upgrade rows follow them";
            var host = new FakeHost();
            host.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            string foreign = StoreText.Replace("Price: $425\n\n", "Price: $425\n* Floodlights    //    Price: $100\n* Fumigator    //    Price: $475\n\n");

            string text = LoadStore(host, foreign).Text;
            AssertContains(text, StoreRowsHead + "* Floodlights    //    Price: $100\n* Fumigator    //    Price: $475\n* Wider Ship    //    Price: $500\n" + StoreRowsTail,
                row + ": the block");
        }

        private static void NoHostStateFallsBackToPointer()
        {
            const string row = "[1878-B1-06 NoHostStateFallsBackToPointer] without host state, or without upgrades to list, the vanilla store gets the pointer line and no rows";
            var waiting = new FakeHost { HostState = false };
            waiting.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            const string pointed = StoreRowsHead + "* More ship upgrades    //    Type UPGRADES\n" + StoreRowsTail;

            string text = LoadStore(waiting).Text;
            AssertContains(text, pointed, row + ": before host state");
            AssertNotContains(text, "Wider Ship", row + ": before host state");

            string empty = LoadStore(new FakeHost()).Text;
            AssertContains(empty, pointed, row + ": the host offers nothing");

            var missing = new FakeHost();
            missing.Missing.Add(ShipUpgradeId.WiderShip);
            missing.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            AssertContains(LoadStore(missing).Text, pointed, row + ": every offered upgrade needs a missing mod");

            string noHeading = "Welcome to the Company store.\n\n* Flashlight  //  Price: $15\n\n";
            var offering = new FakeHost();
            offering.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            string rewritten = LoadStore(offering, noHeading).Text;
            Assert(rewritten == noHeading + "\nSHIP UPGRADES: type UPGRADES to see the ship upgrades.\n",
                row + ": a store page without the heading:\n" + rewritten);
        }

        private static void CustomTerminalOnStoreUnchanged()
        {
            const string row = "[1878-B1-07 CustomTerminalOnStoreUnchanged] with the custom terminal on the vanilla store text is left as vanilla wrote it";
            FakeHost host = OfferingEverything();
            host.Custom = true;
            Assert(LoadStore(host).Text == StoreText, row + ": the store text changed.");
        }

        private static void ListedTitlesBuyable()
        {
            const string row = "[1878-B1-08 ListedTitlesBuyable] every title the vanilla store lists opens that upgrade with buy <title>";
            FakeHost host = OfferingEverything();
            host.Missing.Add(ShipUpgradeId.ShipCameras);
            StoreFixture store = LoadStore(host);

            int heading = store.Text.IndexOf("SHIP UPGRADES:\n", StringComparison.Ordinal);
            int blank = store.Text.IndexOf("\n\n", heading, StringComparison.Ordinal);
            string[] lines = store.Text.Substring(heading, blank - heading).Split('\n').Skip(5).ToArray();
            Assert(lines.Length == ShipUpgradeCatalog.All.Count - 1, row + ": the store lists " + lines.Length + " upgrades:\n" + store.Text);

            foreach (string line in lines)
            {
                int separator = line.IndexOf("    //    ", StringComparison.Ordinal);
                Assert(line.StartsWith("* ", StringComparison.Ordinal) && separator > 2, row + ": a malformed row '" + line + "'.");
                string title = line.Substring(2, separator - 2);
                ShipUpgradeDefinition definition = ShipUpgradeCatalog.All.FirstOrDefault(candidate => string.Equals(candidate.Title, title, StringComparison.OrdinalIgnoreCase));
                Assert(definition != null, row + ": '" + title + "' is no shipped upgrade.");
                TerminalNode opened = Parse(store.Terminal, host, "buy " + title, Terminal.UnknownWordNode);
                Assert(ReferenceEquals(opened, BuyNoun(store.Vanilla, definition.Id).result),
                    row + ": 'buy " + title + "' does not open " + definition.Title + ".");
            }
        }

        // darmuh's node 0_StoreHub, post-processed text saved from a live Pilot game (#1878): no keyword
        // 'store' points at it, its SHIP UPGRADES: rows run straight into the decor text with no blank
        // line, and the text has no trailing newline. Vanilla's 0_StoreHub asset clears the screen
        // (clearPreviousText 1 in sharedassets3.assets), so the fixture nodes do.
        private const string HubBeforeBlockEnd = "Welcome to the Company store. \nUse words BUY and INFO on any item. \n"
            + "Order tools in bulk by typing a number.\n____________________________\n\n\n"
            + "* Walkie-talkie  //  Price: $10\n* Flashlight  //  Price: $15\n* Shovel  //  Price: $30\n* Lockpicker  //  Price: $20\n"
            + "* Pro-flashlight  //  Price: $28\n* Stun grenade  //  Price: $30\n* Boombox  //  Price: $60\n* TZP-Inhalant  //  Price: $80\n"
            + "* Zap gun  //  Price: $400\n* Jetpack  //  Price: $900\n* Extension ladder  //  Price: $60\n* Radar-booster  //  Price: $60\n"
            + "* Spray paint  //  Price: $50\n* Weed killer  //  Price: $20\n* Belt bag  //  Price: $45\n* Medic Bag  //  Price: $300\n"
            + "* Night Vision Goggles  //  Price: $380\n* Heavy Shotgun  //  Price: $110\n* Revolver  //  Price: $80\n"
            + "* Assault Rifle  //  Price: $140\n* Bolt-Action Rifle  //  Price: $165\n* Pistol  //  Price: $95\n* RPG-7  //  Price: $500\n"
            + "* Chainsaw  //  Price: $400\n* Fire Axe  //  Price: $150\n* Extinguisher  //  Price: $80\n* Crowbar  //  Price: $60\n"
            + "* Machete  //  Price: $90\n* Shotgun Shells  //  Price: $20\n* Small Caliber Rounds  //  Price: $20\n"
            + "* Rifle Rounds  //  Price: $30\n* Fuel Tank  //  Price: $25\n* Grenade  //  Price: $40\n* Molotov  //  Price: $60\n"
            + "* Rocket  //  Price: $40\n* Portal Gun  //  Price: $350\n* Flamethrower  //  Price: $120\n\n"
            + "* Cruiser  //  Price: $370\n\n"
            + "SHIP UPGRADES:\n* Inverse Teleporter    //    Price: $425\n* Loud horn    //    Price: $100\n"
            + "* Signal translator    //    Price: $255\n* Teleporter    //    Price: $375\n* Battle table    //    Price: $80\n"
            + "* Bodycam    //    Price: $200\n* CCTV Terminal    //    Price: $200\n";

        private const string HubAfterBlockEnd = "The selection of ship decor rotates per-quota. Be sure to check back next week:\n"
            + "------------------------------\n\nTelevision  //  Price: $130\nGoldfish  //  Price: $50\nHazard suit  //  Price: $90\nTable  //  Price: $70";

        // Also #1904 S6's live Dawn-shaped store (VanillaStoreRowsChecks).
        internal const string StoreHubText = HubBeforeBlockEnd + HubAfterBlockEnd;

        /// <summary>A clearing node no keyword points at, as another mod's store page is, post-processed on a terminal that has registered.</summary>
        private static string LoadHub(FakeHost host, string text, out StoreFixture store)
        {
            store = LoadStore(host);
            var hub = new TerminalNode { name = "0_StoreHub", displayText = text, clearPreviousText = true };
            Assert(!store.Vanilla.List.allKeywords.Any(keyword => keyword != null && ReferenceEquals(keyword.specialKeywordResult, hub)),
                "A keyword points at the fixture hub node.");
            return PostProcess(store.Terminal, host, hub);
        }

        private static void StoreHubNodeGetsRows()
        {
            const string row = "[1878-B1-09 StoreHubNodeGetsRows] a store node no 'store' keyword points at (darmuh's 0_StoreHub) gets the rows right after its last upgrade row, before the decor text and never in the decor list";
            var host = new FakeHost();
            host.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            host.Rows.Add(Row(ShipUpgradeId.SurgeGuard, 0, 500));

            string text = LoadHub(host, StoreHubText, out StoreFixture store);
            const string expected = HubBeforeBlockEnd + "* Wider Ship    //    Price: $500\n* Surge Guard    //    Price: $500\n" + HubAfterBlockEnd;
            Assert(text == expected, row + ": the text:\n" + text);
            AssertContains(text, "* CCTV Terminal    //    Price: $200\n* Wider Ship    //    Price: $500\n", row + ": the rows follow the last upgrade row");
            AssertContains(text, "* Surge Guard    //    Price: $500\nThe selection of ship decor rotates", row + ": the rows end before the decor text");
            AssertNotContains(text, "More ship upgrades", row + ": the pointer line next to the rows");
            Assert(Occurrences(text, "Wider Ship") == 1, row + ": a row is listed more than once.");

            string again = text;
            VanillaUpgradesCommand.OnTextPostProcess(store.Terminal, new TerminalNode { name = "0_StoreHub", clearPreviousText = true }, ref again, host);
            Assert(again == text, row + ": a second post-process changed the text:\n" + again);
        }

        private static void StoreHubNoHostStatePointer()
        {
            const string row = "[1878-B1-10 StoreHubNoHostStatePointer] the same store node without host state gets the pointer line at the same place";
            var waiting = new FakeHost { HostState = false };
            waiting.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));

            string text = LoadHub(waiting, StoreHubText, out _);
            Assert(text == HubBeforeBlockEnd + "* More ship upgrades    //    Type UPGRADES\n" + HubAfterBlockEnd, row + ": the text:\n" + text);
            AssertNotContains(text, "Wider Ship", row + ": before host state");
        }

        private static void OtherPagesUntouched()
        {
            const string row = "[1878-B1-11 OtherPagesUntouched] a node whose text has no SHIP UPGRADES: line (our upgrades page, a page with the appended pointer sentence, any other page) is left as it was";
            FakeHost host = OfferingEverything();
            StoreFixture store = LoadStore(host);
            string page = Load(store.Terminal, host, store.Vanilla.Upgrades.specialKeywordResult).displayText;
            AssertContains(page, "SHIP UPGRADES\n", row + ": our page heading");

            string[] texts =
            {
                page,
                "Welcome to the Company store.\n\n* Flashlight  //  Price: $15\n\nSHIP UPGRADES: type UPGRADES to see the ship upgrades.\n",
                "Welcome to the Company store.\n\n* Flashlight  //  Price: $15\n\nSHIP UPGRADES: type BUY and the upgrade name to buy a ship upgrade.\n",
                "ship upgrades:\n* Loud horn    //    Price: $100\n\nThe selection\n",
                ">MOONS\nTo see the list of moons.\n\n",
            };
            foreach (string text in texts)
            {
                string processed = PostProcess(store.Terminal, host, new TerminalNode { name = "other", displayText = text, clearPreviousText = true });
                Assert(processed == text, row + ": the page changed:\n" + processed);
            }
        }

        // ---- #1878 B1: DawnLib's SHIP UPGRADES rebuild ----

        private const string DecorText = "The selection of ship decor rotates per-quota.";
        private const string Sentinel = "[currentText before the screen pass]";

        // DawnLib's always-in-stock unlockables, vanilla's first, as the live Pilot store listed them.
        private static readonly (string Name, int Price)[] DawnLibUnlockables =
        {
            ("Inverse Teleporter", 425), ("Loud horn", 100), ("Signal translator", 255), ("Teleporter", 375), ("CCTV Terminal", 200),
        };

        private const string DawnLibBlock = "SHIP UPGRADES:\n* Inverse Teleporter    //    Price: $425\n* Loud horn    //    Price: $100\n"
            + "* Signal translator    //    Price: $255\n* Teleporter    //    Price: $375\n* CCTV Terminal    //    Price: $200\n";

        /// <summary>
        /// DawnLib 0.9.25 <c>UnlockableRegistrationHandler.AddShipUpgradesToTerminal</c>, its On. hook around
        /// TextPostProcess and so around our postfix, as decompiled (ordinal search for its culture search on
        /// ASCII): everything from <c>SHIP UPGRADES:</c> up to the decor text goes, and its own heading and rows go in.
        /// </summary>
        private static string DawnLibRebuild(string text)
        {
            int num = text.IndexOf("SHIP UPGRADES:", StringComparison.Ordinal);
            if (num < 0)
                return text;
            int num2 = text.IndexOf(DecorText, num, StringComparison.Ordinal);
            if (num2 >= 0)
                text = text.Remove(num, num2 - num);
            var list = new List<string>(1) { "SHIP UPGRADES:\n" };
            foreach ((string name, int price) in DawnLibUnlockables)
                list.Add($"* {name}    //    Price: ${price}\n");
            return text.Insert(num, string.Join("", list));
        }

        /// <summary>
        /// Vanilla LoadNewNode (Terminal.cs:220-257) for a node that clears the screen: TextPostProcess with our
        /// postfix (inside <paramref name="rebuild"/> when DawnLib is loaded), vanilla's screen write, then our
        /// LoadNewNode postfix. Returns the text vanilla wrote; <paramref name="wrote"/> is the postfix's own write.
        /// </summary>
        private static string LoadScreen(Terminal terminal, FakeHost host, TerminalNode node, Func<string, string> rebuild, out bool wrote)
        {
            string text = "\n\n\n" + node.displayText;
            VanillaUpgradesCommand.OnTextPostProcess(terminal, node, ref text, host);
            if (rebuild != null)
                text = rebuild(text);
            wrote = ScreenPass(terminal, host, node, text);
            return text;
        }

        /// <summary>
        /// Our LoadNewNode postfix on a screen vanilla wrote, its TextChanged having cleared modifyingText.
        /// currentText and textAdded hold sentinels, so a write shows: vanilla's shape (modifyingText set,
        /// currentText the new screen, textAdded 0) when the text changed, nothing touched when it did not.
        /// </summary>
        private static bool ScreenPass(Terminal terminal, FakeHost host, TerminalNode node, string screen)
        {
            terminal.screenText.text = screen;
            terminal.modifyingText = false;
            terminal.currentText = Sentinel;
            terminal.textAdded = 7;
            VanillaUpgradesCommand.OnNodeLoaded(terminal, node, host);
            string after = terminal.screenText.text;
            if (!terminal.modifyingText)
            {
                Assert(after == screen && terminal.currentText == Sentinel && terminal.textAdded == 7,
                    "The screen pass on " + node.name + " touched the terminal without vanilla's write: textAdded " + terminal.textAdded + "\n" + after);
                return false;
            }
            Assert(after != screen && terminal.currentText == after && terminal.textAdded == 0,
                "The screen pass on " + node.name + " did not write as vanilla does: textAdded " + terminal.textAdded
                + ", currentText " + (terminal.currentText == after ? "matches" : "differs") + "\n" + after);
            return true;
        }

        private static void RowsSurviveDawnLibRebuild()
        {
            const string row = "[1878-B1-12 RowsSurviveDawnLibRebuild] after DawnLib rebuilds SHIP UPGRADES: around the TextPostProcess pass, the LoadNewNode pass puts each upgrade row back once, after DawnLib's rows and before the decor text";
            var host = new FakeHost();
            host.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            host.Rows.Add(Row(ShipUpgradeId.SurgeGuard, 0, 500));
            const string ours = "* Wider Ship    //    Price: $500\n* Surge Guard    //    Price: $500\n";
            StoreFixture store = LoadStore(host);

            string written = LoadScreen(store.Terminal, host, store.Vanilla.StorePage, DawnLibRebuild, out bool wrote);
            AssertNotContains(written, "Wider Ship", row + ": the rebuild kept the rows, so nothing is reproduced");
            Assert(wrote, row + ": the screen pass did not write the screen.");
            string expected = "\n\n\n" + StoreText.Substring(0, StoreText.IndexOf("SHIP UPGRADES:", StringComparison.Ordinal))
                + DawnLibBlock + ours + StoreText.Substring(StoreText.IndexOf(DecorText, StringComparison.Ordinal));
            Assert(store.Terminal.screenText.text == expected, row + ": the vanilla store screen:\n" + store.Terminal.screenText.text);

            LoadScreen(store.Terminal, host, store.Vanilla.StorePage, DawnLibRebuild, out _);
            Assert(store.Terminal.screenText.text == expected, row + ": a second load differs:\n" + store.Terminal.screenText.text);

            // darmuh's 0_StoreHub with DawnLib, as on the live Pilot store (#1878).
            var hub = new TerminalNode { name = "0_StoreHub", displayText = StoreHubText, clearPreviousText = true };
            LoadScreen(store.Terminal, host, hub, DawnLibRebuild, out bool hubWrote);
            string hubExpected = "\n\n\n" + StoreHubText.Substring(0, StoreHubText.IndexOf("SHIP UPGRADES:", StringComparison.Ordinal))
                + DawnLibBlock + ours + HubAfterBlockEnd;
            Assert(hubWrote && store.Terminal.screenText.text == hubExpected, row + ": the 0_StoreHub screen:\n" + store.Terminal.screenText.text);

            var waiting = new FakeHost { HostState = false };
            waiting.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            StoreFixture early = LoadStore(waiting);
            LoadScreen(early.Terminal, waiting, early.Vanilla.StorePage, DawnLibRebuild, out bool pointed);
            Assert(pointed, row + ": the pointer line was not written back.");
            AssertContains(early.Terminal.screenText.text, DawnLibBlock + "* More ship upgrades    //    Type UPGRADES\n" + DecorText,
                row + ": the pointer line before host state");
            Assert(Occurrences(early.Terminal.screenText.text, "More ship upgrades") == 1, row + ": the pointer line is listed more than once.");
        }

        private static void ScreenPassIdempotent()
        {
            const string row = "[1878-B1-13 ScreenPassIdempotent] without a rebuild the LoadNewNode pass after the TextPostProcess pass returns the same text and does not write the screen";
            var host = new FakeHost();
            host.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            host.Rows.Add(Row(ShipUpgradeId.SurgeGuard, 0, 500));
            var waiting = new FakeHost { HostState = false };
            StoreFixture store = LoadStore(host);
            StoreFixture early = LoadStore(waiting);
            StoreFixture headless = LoadStore(host, "Welcome to the Company store.\n\n* Flashlight  //  Price: $15\n\n");

            var loads = new (string Name, StoreFixture Store, FakeHost Host, TerminalNode Node, string Expect)[]
            {
                ("the vanilla store", store, host, store.Vanilla.StorePage, "* Surge Guard    //    Price: $500\n"),
                ("0_StoreHub", store, host, new TerminalNode { name = "0_StoreHub", displayText = StoreHubText, clearPreviousText = true }, "* Surge Guard    //    Price: $500\n"),
                ("the store before host state", early, waiting, early.Vanilla.StorePage, "* More ship upgrades    //    Type UPGRADES\n"),
                ("a store without the heading", headless, host, headless.Vanilla.StorePage, "\nSHIP UPGRADES: type UPGRADES to see the ship upgrades.\n"),
            };
            foreach ((string name, StoreFixture fixture, FakeHost owner, TerminalNode node, string expect) in loads)
            {
                string written = LoadScreen(fixture.Terminal, owner, node, null, out bool wrote);
                AssertContains(written, expect, row + ": " + name + " after the TextPostProcess pass");
                Assert(ReferenceEquals(VanillaUpgradesCommand.ApplyStoreText(fixture.Terminal, node, written, owner), written),
                    row + ": " + name + ": the screen pass changed the text.");
                Assert(!wrote, row + ": " + name + ": the screen was written again.");
            }
        }

        private static void ScreenPassSkipsOtherPages()
        {
            const string row = "[1878-B1-14 ScreenPassSkipsOtherPages] the LoadNewNode pass leaves a page without SHIP UPGRADES: (HELP's line is TextPostProcess's alone), the store with the custom terminal on, and an unregistered terminal untouched";
            FakeHost host = OfferingEverything();
            StoreFixture store = LoadStore(host);
            TerminalNode upgrades = store.Vanilla.Upgrades.specialKeywordResult;
            string page = Load(store.Terminal, host, upgrades).displayText;

            var screens = new (TerminalNode Node, string Screen)[]
            {
                (store.Vanilla.HelpPage, "\n\n\n" + HelpText),
                (upgrades, "\n\n\n" + page),
                (new TerminalNode { name = "other", clearPreviousText = true }, "\n\n\n>MOONS\nTo see the list of moons.\n\n"),
                (new TerminalNode { name = "other", clearPreviousText = true }, "\n\n\nWelcome to the Company store.\n\n* Flashlight  //  Price: $15\n\nSHIP UPGRADES: type UPGRADES to see the ship upgrades.\n"),
            };
            foreach ((TerminalNode node, string screen) in screens)
            {
                Assert(ReferenceEquals(VanillaUpgradesCommand.ApplyStoreText(store.Terminal, node, screen, host), screen),
                    row + ": " + node.name + " changed.");
                Assert(!ScreenPass(store.Terminal, host, node, screen), row + ": " + node.name + " was written.");
            }

            string rebuilt = "\n\n\n" + DawnLibRebuild(StoreText);
            host.Custom = true;
            try
            {
                Assert(ReferenceEquals(VanillaUpgradesCommand.ApplyStoreText(store.Terminal, store.Vanilla.StorePage, rebuilt, host), rebuilt),
                    row + ": the store changed with the custom terminal on.");
                Assert(!ScreenPass(store.Terminal, host, store.Vanilla.StorePage, rebuilt), row + ": the store was written with the custom terminal on.");
            }
            finally
            {
                host.Custom = false;
            }

            var unregistered = new Terminal { terminalNodes = store.Vanilla.List };
            Assert(!ScreenPass(unregistered, host, store.Vanilla.StorePage, rebuilt), row + ": a terminal that never registered was written.");
            // The same screen on the registered terminal with the switch off is written: the skips above are the guards.
            Assert(ScreenPass(store.Terminal, host, store.Vanilla.StorePage, rebuilt), row + ": the rebuilt store was not written with the switch off.");
        }

        // A store screen whose SHIP UPGRADES: block and empty decor list fit in the 250 characters a
        // node that keeps the screen shows.
        private const string ShortStoreScreen = "\n\n\nWelcome to the Company store. \nUse words BUY and INFO on any item. \n"
            + "Order tools in bulk by typing a number.\n____________________________\n\n\n"
            + "* Flashlight  //  Price: $15\n\n"
            + "SHIP UPGRADES:\n* Loud horn    //    Price: $100\n\n"
            + "The selection of ship decor rotates per-quota. Be sure to check back next week:\n"
            + "------------------------------\n\n[No items available]\n\n";

        /// <summary>Vanilla LoadNewNode's text for a node that keeps the screen (Terminal.cs:230-235): the old screen, then the node's text, cut to the last 250 characters.</summary>
        private static string KeptScreen(string screen, TerminalNode node)
        {
            string text = "\n\n" + screen + "\n\n" + node.displayText;
            return text.Substring(Math.Max(text.Length - 250, 0));
        }

        private static void CarriedHeadingNotAStorePage()
        {
            const string row = "[1878-B1-15 CarriedHeadingNotAStorePage] a node that keeps the screen with the store's SHIP UPGRADES: rows in its kept tail gets no rows or pointer from either pass; the same text on a clearing node gets them";
            var host = new FakeHost();
            host.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            var waiting = new FakeHost { HostState = false };
            waiting.Rows.Add(Row(ShipUpgradeId.WiderShip, 0, 500));
            StoreFixture store = LoadStore(host);
            StoreFixture early = LoadStore(waiting);

            // Vanilla's CancelPurchase asset keeps the screen (clearPreviousText 0 in sharedassets3.assets).
            var kept = new TerminalNode { name = "CancelPurchase", displayText = "Cancelled order.\n\n", clearPreviousText = false };
            string carried = KeptScreen(ShortStoreScreen, kept);
            Assert(carried.Length == 250, row + ": vanilla's 250-character cut did not apply to the fixture.");
            AssertContains(carried, "\nSHIP UPGRADES:\n* Loud horn    //    Price: $100\n\n", row + ": the kept tail");

            foreach ((string name, StoreFixture fixture, FakeHost owner) in new[] { ("with host state", store, host), ("before host state", early, waiting) })
            {
                string processed = carried;
                VanillaUpgradesCommand.OnTextPostProcess(fixture.Terminal, kept, ref processed, owner);
                Assert(processed == carried, row + ": " + name + ": TextPostProcess added to the kept screen:\n" + processed);
                Assert(ReferenceEquals(VanillaUpgradesCommand.ApplyStoreText(fixture.Terminal, kept, carried, owner), carried),
                    row + ": " + name + ": the screen pass changed the kept screen.");
                Assert(!ScreenPass(fixture.Terminal, owner, kept, carried), row + ": " + name + ": the kept screen was written.");
            }

            var clearing = new TerminalNode { name = "ClearingPage", displayText = carried, clearPreviousText = true };
            const string rows = "* Loud horn    //    Price: $100\n* Wider Ship    //    Price: $500\n\n";
            string processedClearing = carried;
            VanillaUpgradesCommand.OnTextPostProcess(store.Terminal, clearing, ref processedClearing, host);
            AssertContains(processedClearing, rows, row + ": TextPostProcess on the same text on a clearing node");
            Assert(ScreenPass(store.Terminal, host, clearing, carried), row + ": the screen pass did not write the same text on a clearing node.");
            AssertContains(store.Terminal.screenText.text, rows, row + ": the screen pass on a clearing node");
            AssertContains(VanillaUpgradesCommand.ApplyStoreText(early.Terminal, clearing, carried, waiting),
                "* Loud horn    //    Price: $100\n* More ship upgrades    //    Type UPGRADES\n\n", row + ": the pointer on a clearing node before host state");
        }

        // ---- #1904 S3: CONFIRM's result node and the vanilla screen ----

        private const string HostVerdict = "WIDER SHIP installed for $500. Credits remaining: $1500.";

        private static void HostConfirmShowsVerdictOnce()
        {
            const string row = "[1904-S3-01 HostConfirmShowsVerdictOnce] confirm on the host calls purchase once with the armed (id, level) and swaps to a live result node showing the host's verdict (what was installed, the credits remaining) without the client's HUD line; a second confirm reads No upgrade selected";
            FakeHost host = OfferingEverything();
            host.PurchaseText = HostVerdict;
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            var terminal = new Terminal { terminalNodes = vanilla.List, groupCredits = 2000 };
            VanillaUpgradesCommand.Register(terminal, host);

            TerminalNode confirm = Option(Load(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode)), "confirm");
            TerminalNode shown = Load(terminal, host, confirm);
            Assert(host.Purchases.Count == 1 && host.Purchases[0].Id == ShipUpgradeId.WiderShip && host.Purchases[0].Level == 1
                && ReferenceEquals(host.Purchases[0].Terminal, terminal),
                row + ": CONFIRM made " + host.Purchases.Count + " purchase calls, not one for WIDER SHIP level 1.");
            Assert(shown != null && !ReferenceEquals(shown, confirm) && VanillaUpgradesCommand.IsOwnNode(shown)
                && shown.name == VanillaUpgradesCommand.ResultName,
                row + ": CONFIRM did not swap to the live result node.");
            Assert(shown.displayText == HostVerdict + "\n\n", row + ": the host verdict text\n" + shown.displayText);

            TerminalNode again = Load(terminal, host, confirm);
            Assert(host.Purchases.Count == 1, row + ": a second CONFIRM without a new request purchased again.");
            Assert(ReferenceEquals(again, shown) && again.displayText == "No upgrade selected.\n\n", row + ": second CONFIRM\n" + again.displayText);
        }

        private static void DestroyedResultNodeReplaced()
        {
            const string row = "[1904-S3-02 DestroyedResultNodeReplaced] after Unity destroys the result node (only managed code holds it, so Resources.UnloadUnusedAssets does), the next confirm, armed or not, hands on a fresh live result node made as the first: LethalLevelLoader's LoadNewNode prefix reads its name without throwing, and it carries the verdict of the one new purchase";
            FakeHost host = OfferingEverything();
            host.PurchaseText = HostVerdict;
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);

            TerminalNode confirm = Option(Load(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode)), "confirm");
            TerminalNode first = LoadThroughLethalLevelLoader(terminal, host, confirm, row);
            Assert(host.Purchases.Count == 1 && first.displayText == HostVerdict + "\n\n", row + ": the first CONFIRM\n" + first.displayText);

            UnityEngine.Object.Destroy(first);
            Assert(first == null, row + ": the stub does not treat a destroyed node as null.");
            Load(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode));
            TerminalNode second = LoadThroughLethalLevelLoader(terminal, host, confirm, row);
            Assert(host.Purchases.Count == 2 && host.Purchases[1].Id == ShipUpgradeId.WiderShip && host.Purchases[1].Level == 1,
                row + ": the CONFIRM after the destroy made " + (host.Purchases.Count - 1) + " purchase calls, not one for WIDER SHIP level 1.");
            Assert(second != null && !ReferenceEquals(second, first), row + ": the destroyed result node was handed on.");
            Assert(second.displayText == HostVerdict + "\n\n", row + ": the verdict on the fresh node\n" + second.displayText);
            Assert(VanillaUpgradesCommand.IsOwnNode(second) && second.name == VanillaUpgradesCommand.ResultName && second.clearPreviousText
                && second.maxCharactersToType == confirm.maxCharactersToType,
                row + ": the fresh result node is not made as the first one was.");

            UnityEngine.Object.Destroy(second);
            TerminalNode unarmed = LoadThroughLethalLevelLoader(terminal, host, confirm, row);
            Assert(host.Purchases.Count == 2, row + ": a CONFIRM without a request purchased.");
            Assert(unarmed != null && !ReferenceEquals(unarmed, second) && unarmed.displayText == "No upgrade selected.\n\n",
                row + ": the CONFIRM without a request\n" + unarmed.displayText);
        }

        /// <summary>
        /// Vanilla LoadNewNode's prefixes in Harmony order: ours (Priority.First), then LethalLevelLoader
        /// 1.7.13's TerminalManager.OnBeforeLoadNewNode (priority 200), which reads the node's name for its
        /// log (TerminalManager.cs:153); Unity's native GetName throws on a destroyed object.
        /// </summary>
        private static TerminalNode LoadThroughLethalLevelLoader(Terminal terminal, FakeHost host, TerminalNode node, string row)
        {
            VanillaUpgradesCommand.OnLoad(terminal, ref node, host);
            try
            {
                _ = node.name;
            }
            catch (NullReferenceException)
            {
                throw new InvalidOperationException(row + ": LethalLevelLoader's prefix threw reading the name of a destroyed node we handed on.");
            }
            terminal.currentNode = node;
            return node;
        }

        private static void WrapCounterMatchesVanillaMeasure()
        {
            const string row = "[1904-S3-03 WrapCounterMatchesVanillaMeasure] the test's screen-line counter wraps as the vanilla terminal was measured: a 51-character line takes one line, a 52-character one and the 53-character BRIGHTER FLOODLIGHTS row two, a word longer than the width breaks hard, and blank lines at the end are not counted";
            string fits = new string('a', 25) + " " + new string('b', 25);
            Assert(fits.Length == VanillaUpgradesCommand.ScreenColumns && ScreenLineCount(fits) == 1, row + ": a 51-character line.");
            Assert(ScreenLineCount(fits + "b") == 2, row + ": a 52-character line.");
            Assert(ScreenLineCount("* BRIGHTER FLOODLIGHTS  //  Level 0/2  //  Next: $250") == 2, row + ": the 53-character row.");
            Assert(ScreenLineCount(new string('x', 103)) == 3, row + ": a 103-character word.");
            Assert(ScreenLineCount("ab " + new string('x', 60)) == 3, row + ": a 60-character word after a short one.");
            Assert(ScreenLineCount("one\n\ntwo\n\n \n") == 3, row + ": blank lines at the end.");
        }

        private static void DefaultPageFitsVanillaScreen()
        {
            const string row = "[1904-S3-04 DefaultPageFitsVanillaScreen] with the default catalogue and nothing owned or locked, the upgrades page lists every row first, one line each, and the whole page, with the PAINT JOBS schemes and BUY hint after the last row, fits the vanilla terminal's 21 lines at 51 columns";
            FakeHost host = OfferingEverything();
            string page = UpgradesPage(host);
            AssertRowsOnScreen(page, host, row);
            int lines = ScreenLineCount(page);
            Assert(lines <= VanillaUpgradesCommand.ScreenLines, row + ": the page takes " + lines + " screen lines:\n" + page);
            AssertContains(page, "* TURRET  //  Price: $900\n\n"
                + "PAINT JOBS: 1 Company Standard, 2 Hazard Orange,\n3 Deep Navy, 4 Matte Black, 5 Forest Green,\n"
                + "6 Arctic White, 7 Crimson Red, 8 Safety Yellow.\nType BUY PAINT JOBS and a scheme number, e.g. 3.\n\n",
                row + ": the details after the last row, each scheme number on the line of its name");
        }

        private static void EveryRowStartsOnScreen()
        {
            const string row = "[1904-S3-05 EveryRowStartsOnScreen] in every state (all LOCKED with a PAINT JOBS scheme owned, all owned or at max with the longest scheme name owned, 4-digit prices, both together) every row line starts within the vanilla terminal's 21 lines; LOCKED reasons follow the last row in row order, each naming its upgrade, and a selectable upgrade the host refuses reads LOCKED though it owns a scheme; an upgrade the host refuses at its maximum reads as owned, not LOCKED, so with nothing to explain the page ends at the last row";
            // PAINT JOBS owns a scheme: a selectable upgrade the host refuses is LOCKED whatever it owns.
            FakeHost locked = HostWith((definition, index) => index % 2 == 0
                ? Row(definition.Id, definition.SelectableLevels ? LongestLevel(definition) : 0, definition.DefaultPrice, ShipUpgradePurchaseResult.NotInOrbit,
                    definition.Title + " can only be purchased while the ship is in orbit.")
                : Row(definition.Id, definition.SelectableLevels ? LongestLevel(definition) : 0, definition.DefaultPrice, ShipUpgradePurchaseResult.NotAvailable,
                    definition.Title + " is already installed or at maximum level."));
            FakeHost owned = HostWith((definition, _) => Row(definition.Id, definition.SelectableLevels ? LongestLevel(definition) : definition.MaxLevel, 0));
            FakeHost priced = HostWith((definition, _) => Row(definition.Id, definition.MaxLevel > 1 && !definition.SelectableLevels ? 1 : 0, 9999));
            FakeHost both = HostWith((definition, _) => definition.SelectableLevels
                ? Row(definition.Id, LongestLevel(definition), 0)
                : Row(definition.Id, definition.MaxLevel > 1 ? 1 : 0, 9999));
            foreach ((string name, FakeHost host) in new[] { ("all LOCKED", locked), ("all owned or at max", owned), ("4-digit prices", priced), ("the longest scheme owned and 4-digit prices", both) })
                AssertRowsOnScreen(UpgradesPage(host), host, row + ": " + name);

            string reasons = string.Concat(ShipUpgradeCatalog.All.Select((definition, index) => index % 2 == 0
                ? definition.Title + " can only be purchased while the ship is in orbit.\n"
                : definition.Title + ": Not available yet.\n"));
            string lockedPage = UpgradesPage(locked);
            AssertContains(lockedPage, "\n* PAINT JOBS  //  LOCKED\n", row + ": PAINT JOBS, refused while it owns a scheme");
            Assert(lockedPage.EndsWith("  //  LOCKED\n\n" + reasons + "\n", StringComparison.Ordinal),
                row + ": the lock reasons after the last row:\n" + lockedPage);

            // What the host reports for an upgrade at its maximum: refused, with the stock reason.
            FakeHost plain = HostWith((definition, _) => Row(definition.Id, definition.MaxLevel, 0, ShipUpgradePurchaseResult.NotAvailable,
                definition.Title + " is already installed or at maximum level."));
            plain.Missing.Add(ShipUpgradeId.PaintJobs);
            string plainPage = UpgradesPage(plain);
            AssertRowsOnScreen(plainPage, plain, row + ": nothing to explain");
            Assert(plainPage.IndexOf("LOCKED", StringComparison.Ordinal) < 0,
                row + ": an upgrade the host refuses at its maximum reads LOCKED, not owned:\n" + plainPage);
            Assert(plainPage.EndsWith("\n* TURRET  //  INSTALLED\n\n", StringComparison.Ordinal),
                row + ": with nothing to explain the page does not end at the last row:\n" + plainPage);
        }

        private static void DestroyedRequestNodeReplaced()
        {
            const string row = "[1904-S3-25 DestroyedRequestNodeReplaced] with another keyword owning WIDER SHIP's title, no buy noun holds its request node (only managed code does, so Resources.UnloadUnusedAssets destroys it); after Unity destroys it, the next [buy wider ship] hands on a fresh live request node made as the first: LethalLevelLoader's LoadNewNode prefix reads its name without throwing, and its CONFIRM buys WIDER SHIP once";
            FakeHost host = OfferingEverything();
            host.PurchaseText = HostVerdict;
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            vanilla.List.allKeywords = vanilla.List.allKeywords.Append(new TerminalKeyword { name = "RivalWiderShip", word = "wider ship" }).ToArray();
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);

            TerminalNode first = LoadThroughLethalLevelLoader(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode), row);
            Assert(VanillaUpgradesCommand.IsOwnNode(first) && first.name == VanillaUpgradesCommand.RequestNamePrefix + ShipUpgradeId.WiderShip,
                row + ": [buy wider ship] did not open WIDER SHIP's request node.");
            Assert(!vanilla.Buy.compatibleNouns.Any(noun => ReferenceEquals(noun.result, first)),
                row + ": a buy noun holds WIDER SHIP's request node, so Unity would keep it.");
            string name = first.name;
            bool clear = first.clearPreviousText;
            int characters = first.maxCharactersToType;

            UnityEngine.Object.Destroy(first);
            Assert(first == null, row + ": the stub does not treat a destroyed node as null.");
            TerminalNode second = LoadThroughLethalLevelLoader(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode), row);
            Assert(second != null && !ReferenceEquals(second, first) && VanillaUpgradesCommand.IsOwnNode(second),
                row + ": [buy wider ship] after the destroy did not open a fresh request node.");
            Assert(second.name == name && second.clearPreviousText == clear && second.maxCharactersToType == characters,
                row + ": the fresh request node is not made as the first one was.");
            AssertContains(second.displayText, "WIDER SHIP", row + ": the fresh request");
            TerminalNode shown = LoadThroughLethalLevelLoader(terminal, host, Option(second, "confirm"), row);
            Assert(host.Purchases.Count == 1 && host.Purchases[0].Id == ShipUpgradeId.WiderShip && host.Purchases[0].Level == 1,
                row + ": CONFIRM on the fresh request made " + host.Purchases.Count + " purchase calls, not one for WIDER SHIP level 1.");
            Assert(shown.displayText == HostVerdict + "\n\n", row + ": the verdict\n" + shown.displayText);
        }

        private static void DestroyedPageNodeReplaced()
        {
            const string row = "[1904-S3-26 DestroyedPageNodeReplaced] with another keyword owning 'upgrades', no keyword holds the page node (only managed code does, so Resources.UnloadUnusedAssets destroys it); with the custom terminal on, after Unity destroys it the next upgrade match hands on a fresh live page node made as the first: LethalLevelLoader's LoadNewNode prefix reads its name without throwing, and a later match opens that same page";
            FakeHost host = OfferingEverything();
            Vanilla vanilla = VanillaKeywords(withUpgrades: false);
            var rivalPage = new TerminalNode { name = "RivalUpgradesPage", displayText = "RIVAL" };
            vanilla.List.allKeywords = vanilla.List.allKeywords
                .Append(new TerminalKeyword { name = "RivalUpgrades", word = "upgrades", specialKeywordResult = rivalPage }).ToArray();
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);

            host.Custom = true;
            try
            {
                TerminalNode first = LoadThroughLethalLevelLoader(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode), row);
                Assert(VanillaUpgradesCommand.IsPageNode(first), row + ": [buy wider ship] with the custom terminal on did not open the page node.");
                Assert(!vanilla.List.allKeywords.Any(keyword => keyword != null && ReferenceEquals(keyword.specialKeywordResult, first)),
                    row + ": a keyword holds the page node, so Unity would keep it.");
                bool clear = first.clearPreviousText;
                int characters = first.maxCharactersToType;

                UnityEngine.Object.Destroy(first);
                Assert(first == null, row + ": the stub does not treat a destroyed node as null.");
                TerminalNode second = LoadThroughLethalLevelLoader(terminal, host, Parse(terminal, host, "buy wider ship", Terminal.UnknownWordNode), row);
                Assert(second != null && !ReferenceEquals(second, first) && VanillaUpgradesCommand.IsPageNode(second),
                    row + ": the match after the destroy did not open a fresh page node.");
                Assert(second.name == VanillaUpgradesCommand.PageName && second.clearPreviousText == clear && second.maxCharactersToType == characters,
                    row + ": the fresh page node is not made as the first one was.");
                AssertRowsOnScreen(second.displayText, host, row + ": the fresh page");
                Assert(ReferenceEquals(Parse(terminal, host, "buy surge guard", Terminal.UnknownWordNode), second),
                    row + ": a later match did not open the same fresh page.");
            }
            finally
            {
                host.Custom = false;
            }
        }

        /// <summary>The level whose name is the longest.</summary>
        private static int LongestLevel(ShipUpgradeDefinition definition)
            => Enumerable.Range(1, definition.MaxLevel).OrderByDescending(level => definition.LevelName(level).Length).First();

        /// <summary>A host offering every shipped upgrade, in catalogue order, as <paramref name="row"/> makes it from its definition and index.</summary>
        private static FakeHost HostWith(Func<ShipUpgradeDefinition, int, ShipUpgradeRow> row)
        {
            var host = new FakeHost();
            for (int i = 0; i < ShipUpgradeCatalog.All.Count; i++)
                host.Rows.Add(row(ShipUpgradeCatalog.All[i], i));
            return host;
        }

        /// <summary>The upgrades page a registered vanilla terminal prints for <paramref name="host"/>.</summary>
        private static string UpgradesPage(FakeHost host)
        {
            Vanilla vanilla = VanillaKeywords(withUpgrades: true);
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);
            return Load(terminal, host, vanilla.Upgrades.specialKeywordResult).displayText;
        }

        /// <summary>
        /// The page opens with its three header lines, then every offered row in the host's order, one
        /// logical line each (`* TITLE  //  status`), then a blank line; every row starts on one of the
        /// vanilla screen's lines.
        /// </summary>
        private static void AssertRowsOnScreen(string page, FakeHost host, string subject)
        {
            List<ShipUpgradeRow> rows = host.Rows.Where(entry => host.IsUpgradePresent(entry.Id)).ToList();
            string[] header = { "SHIP UPGRADES", "Type BUY and an upgrade name, then CONFIRM.", "____________________________" };
            string[] lines = page.Split('\n');
            Assert(lines.Length > header.Length + rows.Count && lines.Take(header.Length).SequenceEqual(header),
                subject + ": the page does not open with its three header lines:\n" + page);

            int physical = header.Sum(heading => WrappedLines(heading));
            for (int i = 0; i < rows.Count; i++)
            {
                string line = lines[header.Length + i];
                Assert(line.StartsWith("* " + rows[i].Title + "  //  ", StringComparison.Ordinal),
                    subject + ": line " + (header.Length + i + 1) + " is not the " + rows[i].Title + " row, so the rows are not first, in order, one line each:\n" + page);
                Assert(physical + 1 <= VanillaUpgradesCommand.ScreenLines,
                    subject + ": " + rows[i].Title + " starts on screen line " + (physical + 1) + " of " + VanillaUpgradesCommand.ScreenLines + ":\n" + page);
                physical += WrappedLines(line);
            }
            Assert(lines[header.Length + rows.Count].Length == 0, subject + ": the line after the last row is not blank:\n" + page);
        }

        /// <summary>
        /// The screen lines one logical line (no '\n') takes on the vanilla terminal: greedy at spaces to
        /// <see cref="VanillaUpgradesCommand.ScreenColumns"/>, the spaces a wrap falls on dropped, a word
        /// longer than the width broken hard. Spaces at the end never wrap.
        /// </summary>
        private static int WrappedLines(string line)
        {
            int width = VanillaUpgradesCommand.ScreenColumns;
            int lines = 1;
            int column = 0;
            int at = 0;
            while (at < line.Length)
            {
                int gap = 0;
                while (at < line.Length && line[at] == ' ')
                {
                    gap++;
                    at++;
                }
                int start = at;
                while (at < line.Length && line[at] != ' ')
                    at++;
                int word = at - start;
                if (word == 0)
                    break;

                int length = gap + word;
                if (column + length <= width)
                {
                    column += length;
                    continue;
                }
                if (column > 0)
                {
                    lines++;
                    length = word;
                }
                lines += (length - 1) / width;
                column = (length - 1) % width + 1;
            }
            return lines;
        }

        /// <summary>The screen lines <paramref name="text"/> takes, its '\n'-separated lines wrapped; blank lines at its end are not counted.</summary>
        private static int ScreenLineCount(string text)
        {
            string[] lines = text.Split('\n');
            int last = lines.Length - 1;
            while (last >= 0 && string.IsNullOrWhiteSpace(lines[last]))
                last--;
            int count = 0;
            for (int i = 0; i <= last; i++)
                count += WrappedLines(lines[i]);
            return count;
        }

        // ---- fixture ----

        private sealed class FakeHost : IVanillaUpgradesHost
        {
            internal bool Custom;
            internal bool Server = true;
            internal bool HostState = true;
            internal string PurchaseText = string.Empty;
            internal readonly HashSet<ShipUpgradeId> Missing = new();
            internal readonly HashSet<string> Applications = new(StringComparer.OrdinalIgnoreCase);
            internal readonly List<ShipUpgradeRow> Rows = new();
            internal readonly Dictionary<(ShipUpgradeId, int), int> Prices = new();
            internal readonly List<(Terminal Terminal, ShipUpgradeId Id, int Level)> Purchases = new();

            public bool CustomTerminalEnabled => Custom;
            public bool IsServer => Server;
            public bool HasHostState => HostState;
            public bool IsUpgradePresent(ShipUpgradeId id) => !Missing.Contains(id);
            public bool IsApplicationCommand(string command) => Applications.Contains(command);

            public void ReadRows(List<ShipUpgradeRow> into)
            {
                into.Clear();
                into.AddRange(Rows);
            }

            public bool TryGetLevelPrice(ShipUpgradeId id, int level, out int price) => Prices.TryGetValue((id, level), out price);

            public string Purchase(Terminal terminal, ShipUpgradeId id, int level)
            {
                Purchases.Add((terminal, id, level));
                return PurchaseText;
            }
        }

        private sealed class Vanilla
        {
            internal TerminalNodesList List;
            internal TerminalKeyword Buy, Upgrades;
            internal TerminalNode BuyFlashlight, BuySurvivalKit, CosmeticsList, HelpPage, StorePage;
        }

        /// <summary>The vanilla words these rows meet: buy with two item nouns, confirm/deny, help, store and (optionally) upgrades.</summary>
        private static Vanilla VanillaKeywords(bool withUpgrades)
        {
            var vanilla = new Vanilla();
            vanilla.Buy = new TerminalKeyword { name = "Buy", word = "buy", isVerb = true };
            vanilla.BuyFlashlight = new TerminalNode { name = "buyFlashlight", buyItemIndex = 0, itemCost = 15 };
            vanilla.BuySurvivalKit = new TerminalNode { name = "buySurvivalKit", buyItemIndex = 13, itemCost = 25 };
            var flashlight = new TerminalKeyword { name = "Flashlight", word = "flashlight", defaultVerb = vanilla.Buy };
            var survivalKit = new TerminalKeyword { name = "SurvivalKit", word = "survival kit", defaultVerb = vanilla.Buy };
            vanilla.Buy.compatibleNouns = new[]
            {
                new CompatibleNoun(flashlight, vanilla.BuyFlashlight),
                new CompatibleNoun(survivalKit, vanilla.BuySurvivalKit),
            };
            vanilla.HelpPage = new TerminalNode { name = "HelpCommands", displayText = HelpText, clearPreviousText = true };
            vanilla.StorePage = new TerminalNode { name = "0_StoreHub", displayText = StoreText, clearPreviousText = true };
            vanilla.CosmeticsList = new TerminalNode { name = "ShipCosmeticsList", displayText = "To order any item, use the word BUY.\n" };

            var keywords = new List<TerminalKeyword>
            {
                vanilla.Buy, flashlight, survivalKit,
                new TerminalKeyword { name = "Confirm", word = "confirm", isVerb = true },
                new TerminalKeyword { name = "Deny", word = "deny", isVerb = true },
                new TerminalKeyword { name = "Help", word = "help", specialKeywordResult = vanilla.HelpPage },
                new TerminalKeyword { name = "Store", word = "store", specialKeywordResult = vanilla.StorePage },
            };
            if (withUpgrades)
            {
                vanilla.Upgrades = new TerminalKeyword { name = "Upgrades", word = "upgrades", specialKeywordResult = vanilla.CosmeticsList };
                keywords.Add(vanilla.Upgrades);
            }
            vanilla.List = new TerminalNodesList { allKeywords = keywords.ToArray() };
            return vanilla;
        }

        /// <summary>Every shipped upgrade offered at level 0 for its default price, every level priced the same.</summary>
        private static FakeHost OfferingEverything()
        {
            var host = new FakeHost();
            foreach (ShipUpgradeDefinition definition in ShipUpgradeCatalog.All)
            {
                host.Rows.Add(Row(definition.Id, 0, definition.DefaultPrice));
                for (int level = 1; level <= definition.MaxLevel; level++)
                    host.Prices[(definition.Id, level)] = definition.DefaultPrice;
            }
            return host;
        }

        private static ShipUpgradeRow Row(ShipUpgradeId id, int level, int cost,
            ShipUpgradePurchaseResult availability = ShipUpgradePurchaseResult.Success, string reason = "")
        {
            Assert(ShipUpgradeCatalog.TryGet(id, out ShipUpgradeDefinition definition), "The shipped catalogue lost " + id + ".");
            return new ShipUpgradeRow
            {
                Id = id,
                Title = definition.Title,
                ShortDescription = definition.ShortDescription,
                Level = level,
                Cost = cost,
                Available = availability == ShipUpgradePurchaseResult.Success,
                Availability = availability,
                LockedReason = reason,
            };
        }

        /// <summary>Vanilla's typed sentence and what its own parse answered, through the postfix.</summary>
        private static TerminalNode Parse(Terminal terminal, FakeHost host, string sentence, TerminalNode vanillaResult)
        {
            terminal.screenText.text = "Welcome.\n\n" + sentence;
            terminal.textAdded = sentence.Length;
            TerminalNode result = vanillaResult;
            VanillaUpgradesCommand.OnParsed(terminal, ref result, host);
            return result;
        }

        /// <summary>Vanilla's LoadNewNode: the prefix may swap the node, which then becomes current.</summary>
        private static TerminalNode Load(Terminal terminal, FakeHost host, TerminalNode node)
        {
            VanillaUpgradesCommand.OnLoad(terminal, ref node, host);
            terminal.currentNode = node;
            return node;
        }

        private static void ExpectRequest(Terminal terminal, FakeHost host, string sentence, TerminalNode vanillaResult, string install, string row)
        {
            TerminalNode shown = Load(terminal, host, Parse(terminal, host, sentence, vanillaResult));
            AssertContains(shown.displayText, "You have requested to install " + install, row + ": '" + sentence + "'");
            Load(terminal, host, Option(shown, "deny"));
        }

        private static string PostProcess(Terminal terminal, FakeHost host, TerminalNode node)
        {
            string text = node.displayText;
            VanillaUpgradesCommand.OnTextPostProcess(terminal, node, ref text, host);
            string again = text;
            VanillaUpgradesCommand.OnTextPostProcess(terminal, node, ref again, host);
            Assert(again == text, "Post-processing " + node.name + " twice added its line again:\n" + again);
            return text;
        }

        private static void AssertRenderedOnlyBy(Terminal owner, Terminal older, FakeHost host, TerminalNode node, string expected, string subject)
        {
            Assert(node != null, subject + " has no result node.");
            node.displayText = string.Empty;
            TerminalNode loaded = node;
            VanillaUpgradesCommand.OnLoad(older, ref loaded, host);
            Assert(node.displayText == string.Empty, subject + " is still bound to the older terminal.");
            VanillaUpgradesCommand.OnLoad(owner, ref loaded, host);
            AssertContains(node.displayText, expected, subject + " on the newest terminal");
        }

        private static TerminalKeyword[] Words(TerminalNodesList list, string word)
            => list.allKeywords.Where(keyword => keyword != null && string.Equals(keyword.word, word, StringComparison.OrdinalIgnoreCase)).ToArray();

        private static CompatibleNoun BuyNoun(Vanilla vanilla, ShipUpgradeId id)
        {
            ShipUpgradeCatalog.TryGet(id, out ShipUpgradeDefinition definition);
            string word = VanillaUpgradesCommand.Normalize(definition.Title);
            CompatibleNoun noun = vanilla.Buy.compatibleNouns.FirstOrDefault(option => option.noun != null && option.noun.word == word);
            Assert(noun != null, "No buy noun for '" + word + "'.");
            return noun;
        }

        private static TerminalNode Option(TerminalNode request, string word)
        {
            CompatibleNoun option = (request.terminalOptions ?? Array.Empty<CompatibleNoun>())
                .FirstOrDefault(candidate => candidate.noun != null && candidate.noun.word == word);
            Assert(option != null && option.result != null, request.name + " has no '" + word + "' option.");
            return option.result;
        }

        private static int Logged(string fragment) => TerminalBootstrap.Log.Warnings.Count(warning => warning.Contains(fragment));

        private static void AssertContains(string source, string expected, string subject)
            => Assert((source ?? string.Empty).IndexOf(expected, StringComparison.Ordinal) >= 0, subject + " is missing: " + expected + "\n" + source);

        private static void AssertNotContains(string source, string forbidden, string subject)
            => Assert((source ?? string.Empty).IndexOf(forbidden, StringComparison.Ordinal) < 0, subject + " leaked: " + forbidden + "\n" + source);
    }
}
