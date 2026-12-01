using System;
using System.Collections.Generic;
using System.Text;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.ShipSystems.Store;
using Y4NGZCompany.ShipSystems.Surveillance;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class StoreCatalogChecks
    {
        internal static void Run()
        {
            BuyNounsClassifyByNodeIndex();
            OverridesReclassifyAndHide();
            OwnedStateFromUnlockables();
            PurchaseYieldsNounToVanillaSeam();
            LguAbsentOrPresent();
            CctvAlwaysVanillaStore();
            NegativePriceIsNotForSale();
            CctvPurchaseIdsResolveOwnUnlockable();
            NoNounShipUpgradeListedOnce();
            NoNounPassSkipsOthers();
            NoNounOverridePlacesSection();
            NoNounDirectBuyNodeNotListed();
            ShipInventoryLoadsOwnNode();
            VanillaParseReachesOwnNode();
            ItemAndVehicleWordsUnchanged();
            OneLetterWordLoadsNode();
            SharedNounSecondLoadsNode();
        }

        private static void BuyNounsClassifyByNodeIndex()
        {
            const string row = "[S5-R1 BuyNounsClassifyByNodeIndex]";
            TerminalKeyword[] keywords = Keywords();
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, new StoreLookups(), StoreClassificationOverrides.Empty, entries);
            // #1560 S4: buy nouns without ids are listed as Other (STORE / ITEMS).
            Equal(7, entries.Count, row + " indexless noun kept, duplicate and invalid nouns dropped");
            string[] names = { "Teleporter", "Signal Translator", "Vintage Record Player", "suit", "Shovel", "Company Cruiser", "bundle-word" };
            string[] nouns = { "tele", "transmit", "JuKeBoX", "suit", "spade", "cruiser", "bundle-word" };
            StoreEntryKind[] kinds =
            {
                StoreEntryKind.Upgrade, StoreEntryKind.Upgrade, StoreEntryKind.Furniture,
                StoreEntryKind.Furniture, StoreEntryKind.Item, StoreEntryKind.Vehicle, StoreEntryKind.Item,
            };
            int[] prices = { 375, 255, 120, 90, 30, 400, 0 };
            for (int i = 0; i < entries.Count; i++)
            {
                Equal(names[i], entries[i].Name, row + " name/order " + i);
                Equal(nouns[i], entries[i].Noun, row + " noun/order " + i);
                Equal(kinds[i], entries[i].Kind, row + " kind " + i);
                Equal(prices[i], entries[i].Price, row + " price source " + i);
            }
            Equal(true, ReferenceEquals(keywords[3], StoreCatalog.FindBuyVerb(keywords)), row + " requires a buy verb, case-insensitive");
            Equal(0, entries[0].ShipUnlockableId, row + " unlockable index takes priority");
            Equal(-1, entries[0].BuyItemIndex, row + " unlockable does not also become an item");
            Equal(0, entries[4].BuyItemIndex, row + " item index has its own deduplication");
            Equal(-1, entries[4].BuyVehicleIndex, row + " item index takes priority over vehicle");
            Equal(0, entries[5].BuyVehicleIndex, row + " vehicle index has its own deduplication");
            Equal(true, ReferenceEquals(keywords[3].compatibleNouns[0].result, entries[0].Node), row + " retains vanilla purchase node");

            StoreCatalog.Discover(keywords, new StoreLookups(), StoreClassificationOverrides.Empty, entries);
            Equal(7, entries.Count, row + " reopening replaces, not appends");
            StoreCatalog.Discover(new[] { keywords[1] }, new StoreLookups(), StoreClassificationOverrides.Empty, entries);
            Equal(0, entries.Count, row + " no buy verb clears stale entries");
            Equal<TerminalKeyword>(null, StoreCatalog.FindBuyVerb(null), row + " absent keywords");
        }

        private static void OverridesReclassifyAndHide()
        {
            const string row = "[S5-R2 OverridesReclassifyAndHide]";
            var rejected = new List<string>();
            StoreClassificationOverrides overrides = StoreClassificationOverrides.Parse(
                "Teleporter=Furniture; jukebox=upgrade, Shovel=Hide, bad, X=Nope", rejected);
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(Keywords(), new StoreLookups(), overrides, entries);
            // #1560 S4: buy nouns without ids are listed as Other (STORE / ITEMS).
            Equal(6, entries.Count, row + " hides the item");
            Equal(StoreEntryKind.Furniture, entries[0].Kind, row + " name reclassifies upgrade");
            Equal(StoreEntryKind.Upgrade, entries[2].Kind, row + " mixed-case noun reclassifies furniture");
            Equal("Company Cruiser", entries[4].Name, row + " hidden Shovel leaves no row");
            Equal(StoreClassificationOverride.Furniture, overrides.Lookup("TELEPORTER", "tele"), row + " case-insensitive display name");
            Equal(2, rejected.Count, row + " rejected entry count");
            Equal("bad", rejected[0], row + " missing separator");
            Equal("X=Nope", rejected[1], row + " unknown value");

            overrides = StoreClassificationOverrides.Parse(" tele = Hide \r\n TELE = Upgrade ; spade=Upgrade; cruiser=Furniture");
            Equal(StoreClassificationOverride.Upgrade, overrides.Lookup("Teleporter", "tele"), row + " later duplicate wins after trimming");
            StoreCatalog.Discover(Keywords(), new StoreLookups(), overrides, entries);
            Equal(StoreEntryKind.Upgrade, entries[4].Kind, row + " item can become an upgrade");
            Equal(StoreEntryKind.Furniture, entries[5].Kind, row + " vehicle can become furniture");
            Equal(StoreClassificationOverride.None, StoreClassificationOverrides.Parse(null).Lookup("Teleporter", "tele"), row + " null config has no overrides");
            Equal(StoreClassificationOverride.None, StoreClassificationOverrides.Parse(" \r\n ").Lookup("Teleporter", "tele"), row + " blank config has no overrides");
            rejected.Clear();
            overrides = StoreClassificationOverrides.Parse(" =Hide; Teleporter=2", rejected);
            Equal(2, rejected.Count, row + " empty name and numeric value are rejected");
            Equal(StoreClassificationOverride.None, overrides.Lookup("Teleporter", "tele"), row + " malformed overrides cannot hide entries");
        }

        private static void OwnedStateFromUnlockables()
        {
            const string row = "[S5-R3 OwnedStateFromUnlockables]";
            var lookups = new StoreLookups();
            lookups.Unlockables[0] = new StoreUnlockableFacts("Teleporter", true, true, false, true, true, false);
            lookups.Unlockables[1] = new StoreUnlockableFacts("Signal Translator", false, false, false, false, false, true);
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Empty, entries);
            Equal(true, entries[0].Owned, row + " owned unlockable");
            Equal(true, entries[0].InStorage, row + " stored unlockable");
            Equal(false, entries[0].InStock, row + " stock comes from facts, not classification");
            Equal(false, entries[1].Owned, row + " unowned unlockable");
            Equal(false, entries[1].InStorage, row + " unstored unlockable");
            Equal(true, entries[1].InStock, row + " in-stock unlockable");
            for (int i = 4; i < entries.Count; i++)
            {
                Equal(false, entries[i].Owned, row + " item/vehicle is not an owned unlockable");
                Equal(false, entries[i].InStorage, row + " item/vehicle is not stored furniture");
                Equal(true, entries[i].InStock, row + " item/vehicle is available");
            }
        }

        private static void PurchaseYieldsNounToVanillaSeam()
        {
            const string row = "[S5-R4 PurchaseYieldsNounToVanillaSeam]";
            var lookups = new StoreLookups();
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Empty, entries);
            // #1560 S4: buy nouns without ids are listed as Other (STORE / ITEMS).
            // #1904: vanilla lower-cases what is typed, so the unlockable noun JuKeBoX never matches itself; its row loads its node.
            string[] submits = { "buy tele", "buy transmit", null, "buy suit", "buy spade", "buy cruiser", "buy bundle-word" };
            Equal(submits.Length, entries.Count, row + " discovers every purchase kind");
            for (int i = 0; i < entries.Count; i++)
                Equal(submits[i], entries[i].SubmitText, row + " vanilla receives noun rather than display name " + i);
        }

        private static void NegativePriceIsNotForSale()
        {
            const string row = "[S5-R7 NegativePriceIsNotForSale]";
            var lookups = new StoreLookups();
            lookups.Unlockables[10] = new StoreUnlockableFacts("Cupboard", false, true, false, true, false, true);
            lookups.Unlockables[11] = new StoreUnlockableFacts("Bunkbeds", false, true, false, true, false, true);
            lookups.Unlockables[12] = new StoreUnlockableFacts("Table", false, true, false, true, false, true);
            var keywords = new[]
            {
                new TerminalKeyword
                {
                    word = "buy", isVerb = true,
                    compatibleNouns = new[]
                    {
                        Noun("cupboard", new TerminalNode { shipUnlockableID = 10, itemCost = -1 }),
                        Noun("bunkbeds", new TerminalNode { shipUnlockableID = 11, itemCost = -1 }),
                        Noun("table", new TerminalNode { shipUnlockableID = 12, itemCost = 60 }),
                    },
                },
            };
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, lookups, StoreClassificationOverrides.Empty, entries);
            Equal(1, entries.Count, row + " owned starting furniture priced -1 is not listed");
            Equal("Table", entries[0].Name, row + " positively priced owned unlockable stays listed");
            Equal(60, entries[0].Price, row + " price is the node cost");
            Equal(true, entries[0].Owned, row + " listed unlockable stays marked owned");
        }

        private static void LguAbsentOrPresent()
        {
            const string row = "[S5-R5 LguAbsentOrPresent]";
            Equal<LguUpgradeSource>(null, LguUpgradeSource.TryBind(_ => null, out _), row + " absent LGU");
            Equal<LguUpgradeSource>(null, LguUpgradeSource.TryBind(_ => typeof(MissingPriceUpgradeApi), out _), row + " missing price method rejects shape");
            Equal<LguUpgradeSource>(null, LguUpgradeSource.TryBind(_ => throw new TypeLoadException(), out _), row + " resolver failure is optional");
            LguUpgradeSource source = LguUpgradeSource.TryBind(name => name == LguUpgradeSource.ApiTypeName ? typeof(FakeUpgradeApi) : null, out _);
            Equal(true, source != null, row + " binds supported API");
            var rows = new List<LguUpgradeRow>();
            FakeUpgradeApi.Nodes.Clear();
            try
            {
                FakeUpgradeApi.Nodes.Add(new FakeUpgradeNode { Name = "Locked", Visible = true, UnlockPrice = 100, MaxUpgrade = 2 });
                FakeUpgradeApi.Nodes.Add(new FakeUpgradeNode { Name = "Mid-rank", Visible = true, Prices = new[] { 120, 240, 480 }, Unlocked = true, CurrentUpgrade = 1, MaxUpgrade = 3 });
                FakeUpgradeApi.Nodes.Add(new FakeUpgradeNode { Name = "Maxed", Visible = true, Prices = new[] { 100, 200 }, Unlocked = true, CurrentUpgrade = 2, MaxUpgrade = 2 });
                FakeUpgradeApi.Nodes.Add(new FakeUpgradeNode { Name = "Invisible", Visible = false, UnlockPrice = 500 });
                FakeUpgradeApi.Nodes.Add(new FakeUpgradeNode { Name = "Free", Visible = true, Prices = Array.Empty<int>() });
                source.Read(rows, out _);
                Equal(3, rows.Count, row + " hides invisible and free unpriced nodes");
                CheckUpgradeRow(rows[0], "Locked", 0, 3, 100, false, row);
                CheckUpgradeRow(rows[1], "Mid-rank", 2, 4, 240, false, row);
                CheckUpgradeRow(rows[2], "Maxed", 3, 3, 0, true, row);

                FakeUpgradeApi.Nodes.Clear();
                FakeUpgradeApi.Nodes.Add(new FakeUpgradeNode { Name = "Below zero", Visible = true, UnlockPrice = 50, Unlocked = true, CurrentUpgrade = -2, MaxUpgrade = 2 });
                FakeUpgradeApi.Nodes.Add(new FakeUpgradeNode { Name = "Past max", Visible = true, UnlockPrice = 50, Unlocked = true, CurrentUpgrade = 9, MaxUpgrade = 2 });
                source.Read(rows, out _);
                Equal(2, rows.Count, row + " reads current live list rather than a bind-time copy");
                CheckUpgradeRow(rows[0], "Below zero", 1, 3, 50, false, row);
                CheckUpgradeRow(rows[1], "Past max", 3, 3, 0, true, row);

                FakeUpgradeApi.Nodes.Add(new FakeUpgradeNode { Name = "Throwing", Visible = true, UnlockPrice = 50, ThrowOnPrice = true });
                source.Read(rows, out _);
                Equal(0, rows.Count, row + " failed read clears both stale and partial rows");
            }
            finally
            {
                FakeUpgradeApi.Nodes.Clear();
            }
        }

        private static void CctvAlwaysVanillaStore()
        {
            const string row = "[S5-R6 CctvAlwaysVanillaStore]";
            foreach (bool shipSystemsLoaded in new[] { true, false })
            {
                CctvStoreListing listing = CCTVTerminalUnlockableListing.Resolve(350, shipSystemsLoaded);
                Equal(true, listing.ListedInStore, row + " remains in vanilla store with ShipSystems=" + shipSystemsLoaded);
                Equal(true, listing.AlwaysInStock, row + " does not rotate with ShipSystems=" + shipSystemsLoaded);
                Equal(350, listing.Price, row + " keeps configured price with ShipSystems=" + shipSystemsLoaded);
            }
            Equal(200, CCTVTerminalUnlockableListing.Resolve(null, true).Price, row + " missing config uses default");
            Equal(0, CCTVTerminalUnlockableListing.Resolve(-5, false).Price, row + " negative price clamps to zero");
        }

        private static void CctvPurchaseIdsResolveOwnUnlockable()
        {
            const string row = "[S5-R8 CctvPurchaseIdsResolveOwnUnlockable]";
            const int staleId = 1;
            var other = new UnlockableItem { unlockableName = "Teleporter" };
            var confirm = new TerminalNode { shipUnlockableID = staleId };
            var request = new TerminalNode
            {
                shipUnlockableID = staleId,
                terminalOptions = new[] { Noun("confirm", confirm) },
            };
            var cctv = new UnlockableItem { unlockableName = "CCTV Terminal", shopSelectionNode = request };
            StartOfRound previousRound = StartOfRound.Instance;
            try
            {
                StartOfRound.Instance = new StartOfRound
                {
                    unlockablesList = new UnlockablesList
                    {
                        // Dawn's purchase counter skips these three hidden unlockables, but vanilla's list does not.
                        unlockables = new List<UnlockableItem>
                        {
                            new UnlockableItem { alreadyUnlocked = true },
                            other,
                            new UnlockableItem { alreadyUnlocked = true },
                            new UnlockableItem { alreadyUnlocked = true },
                            cctv,
                        },
                    },
                };

                Equal(true, ReferenceEquals(other, StartOfRound.Instance.unlockablesList.unlockables[request.shipUnlockableID]),
                    row + " precondition: stale request selects the other unlockable");
                Equal(true, ReferenceEquals(other, StartOfRound.Instance.unlockablesList.unlockables[confirm.shipUnlockableID]),
                    row + " precondition: stale confirmation selects the other unlockable");

                DawnLibCompat.SyncShopUnlockableIds(cctv, out _, out _);

                Equal(true, ReferenceEquals(cctv, StartOfRound.Instance.unlockablesList.unlockables[request.shipUnlockableID]),
                    row + " request purchase resolves to CCTV Terminal, not the stale unlockable");
                Equal(true, ReferenceEquals(cctv, StartOfRound.Instance.unlockablesList.unlockables[confirm.shipUnlockableID]),
                    row + " confirmed purchase resolves to CCTV Terminal, not the stale unlockable");
            }
            finally
            {
                StartOfRound.Instance = previousRound;
            }
        }

        // #1878: a mod's ship unlockable with no buy noun, sold only through its own shop node.
        private static void NoNounShipUpgradeListedOnce()
        {
            const string row = "[1878-B3-09 NoNounShipUpgradeListedOnce]";
            var lookups = new StoreLookups { Count = 35 };
            var fumigator = new TerminalNode { shipUnlockableID = 34, itemCost = 475, isConfirmationNode = true, overrideOptions = true };
            lookups.Unlockables[34] = new StoreUnlockableFacts("Fumigator", true, true, false, false, false, true);
            lookups.ShopNodes[34] = fumigator;
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Empty, entries);
            Equal(8, entries.Count, row + " the seven buy-noun entries and the shop-node entry");
            StoreEntry entry = entries[7];
            Equal("Fumigator", entry.Name, row + " name from the unlockable");
            Equal<string>(null, entry.Noun, row + " no buy noun");
            Equal<string>(null, entry.SubmitText, row + " no buy text for vanilla's parser");
            Equal(StoreEntryKind.Upgrade, entry.Kind, row + " kind");
            Equal(true, entry.ListUnderShip, row + " listed under SHIP");
            Equal(475, entry.Price, row + " price is the shop node's cost");
            Equal(34, entry.ShipUnlockableId, row + " unlockable id");
            Equal(true, ReferenceEquals(fumigator, entry.Node), row + " the purchase loads the shop node");
            Equal(false, entry.Owned, row + " not owned");
            Equal(true, entry.InStock, row + " in stock");

            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Empty, entries);
            Equal(8, entries.Count, row + " reopening lists it once");
        }

        private static void NoNounPassSkipsOthers()
        {
            const string row = "[1878-B3-10 NoNounPassSkipsOthers]";
            var lookups = new StoreLookups { Count = 42 };
            void Unlockable(int id, string name, bool alwaysInStock, bool placeable, bool isSuit, TerminalNode shopNode)
            {
                lookups.Unlockables[id] = new StoreUnlockableFacts(name, alwaysInStock, placeable, isSuit, false, false, true);
                if (shopNode != null)
                    lookups.ShopNodes[id] = shopNode;
            }

            Unlockable(34, "Ship Node Relay", true, true, false, null);
            Unlockable(35, "Loud horn", true, true, false, new TerminalNode { shipUnlockableID = 35, itemCost = 100, isConfirmationNode = true });
            Unlockable(36, "Mod Suit", true, false, true, new TerminalNode { shipUnlockableID = 36, itemCost = 60, isConfirmationNode = true });
            Unlockable(37, "Mod Locker", true, true, false, new TerminalNode { shipUnlockableID = 37, itemCost = 90, isConfirmationNode = true });
            lookups.AlreadyUnlocked.Add(37);
            Unlockable(38, "Mod Rug", false, true, false, new TerminalNode { shipUnlockableID = 38, itemCost = 40, isConfirmationNode = true });
            Unlockable(39, "Energy Discharge System", true, true, false, new TerminalNode { shipUnlockableID = 12, itemCost = 400, isConfirmationNode = true });
            Unlockable(40, "Healing Gas Dispenser", true, true, false, new TerminalNode { shipUnlockableID = 40, itemCost = -1, isConfirmationNode = true });
            var floodlights = new TerminalNode { shipUnlockableID = 41, itemCost = 100, isConfirmationNode = true };
            Unlockable(41, "Floodlights", true, true, false, floodlights);
            // Vanilla's allKeywords holds the noun keyword as well as the verb.
            var floodlightsWord = new TerminalKeyword { word = "floodlights" };
            var keywords = new[]
            {
                new TerminalKeyword { word = "buy", isVerb = true, compatibleNouns = new[] { new CompatibleNoun(floodlightsWord, floodlights) } },
                floodlightsWord,
            };
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, lookups, StoreClassificationOverrides.Empty, entries);
            Equal(1, entries.Count, row + " no shop node, vanilla, suit, already unlocked, furniture, another unlockable's node"
                + " and a negative price add nothing");
            Equal("buy floodlights", entries[0].SubmitText, row + " an unlockable with a buy noun and a shop node is listed once, by its noun");
            Equal(true, entries[0].ListUnderShip, row + " the buy-noun entry is still a mod ship upgrade");
        }

        private static void NoNounOverridePlacesSection()
        {
            const string row = "[1878-B3-11 NoNounOverridePlacesSection]";
            var lookups = new StoreLookups { Count = 36 };
            lookups.Unlockables[34] = new StoreUnlockableFacts("Healing Gas Dispenser", true, true, false, false, false, true);
            lookups.ShopNodes[34] = new TerminalNode { shipUnlockableID = 34, itemCost = 500, isConfirmationNode = true };
            lookups.Unlockables[35] = new StoreUnlockableFacts("Mod Rug", false, true, false, false, false, true);
            lookups.ShopNodes[35] = new TerminalNode { shipUnlockableID = 35, itemCost = 40, isConfirmationNode = true };
            var entries = new List<StoreEntry>();
            StoreEntry Find(int id)
            {
                foreach (StoreEntry entry in entries)
                {
                    if (entry.ShipUnlockableId == id)
                        return entry;
                }
                return null;
            }

            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Parse("Healing Gas Dispenser=Upgrade; Mod Rug=Upgrade"), entries);
            Equal(true, Find(34) != null && Find(34).Kind == StoreEntryKind.Upgrade && !Find(34).ListUnderShip,
                row + " Name=Upgrade lists a shop-node upgrade under SYSTEMS");
            Equal(true, Find(35) != null && Find(35).Kind == StoreEntryKind.Upgrade && !Find(35).ListUnderShip,
                row + " Name=Upgrade lists shop-node furniture under SYSTEMS");

            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Parse("Healing Gas Dispenser=Furniture; Mod Rug=Furniture"), entries);
            Equal(true, Find(34) != null && Find(34).Kind == StoreEntryKind.Furniture && !Find(34).ListUnderShip,
                row + " Name=Furniture lists a shop-node upgrade under FURNITURE");
            Equal(true, Find(35) != null && Find(35).Kind == StoreEntryKind.Furniture,
                row + " Name=Furniture lists shop-node furniture under FURNITURE");

            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Parse("healing gas dispenser=Hide"), entries);
            Equal(true, Find(34) == null, row + " Name=Hide, any case, lists nothing");
            Equal(true, Find(35) == null, row + " furniture with no override and no buy noun stays unlisted");
        }

        // A mod's node that buys on one Enter would skip CONFIRM, so the no-noun pass leaves it to vanilla's terminal.
        private static void NoNounDirectBuyNodeNotListed()
        {
            const string row = "[1878-B3-16 DirectBuyNodeNotListed]";
            var lookups = new StoreLookups { Count = 35 };
            lookups.Unlockables[34] = new StoreUnlockableFacts("Direct Buy Relay", true, true, false, false, false, true,
                StoreModHint.None, unlockableId: 34);
            lookups.ShopNodes[34] = new TerminalNode { shipUnlockableID = 34, itemCost = 200, buyUnlockable = true, isConfirmationNode = false };
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Empty, entries);
            Equal(7, entries.Count, row + " only the seven buy-noun entries; the one-Enter node adds nothing");

            StoreCatalog.Discover(Keywords(), lookups, StoreClassificationOverrides.Parse("Direct Buy Relay=Upgrade"), entries);
            Equal(7, entries.Count, row + " an override does not list a one-Enter node either");
        }

        // ---- #1904: a ship unlockable whose buy noun vanilla's parser cannot reach is bought through its own node ----

        private const int ShipInventoryId = 39;

        /// <summary>
        /// ShipInventoryUpdated 2.0.10 beside Beanies Ship Upgrades, with the vanilla keywords a buy passes through.
        /// LethalLevelLoader registers each Beanies upgrade as a buy noun (<c>ShipNodeRelayKeyword</c>, word
        /// <c>shipnoderelay</c>, default verb buy) on a CONFIRM / DENY buy node (<c>ShipNodeRelayBuy</c>: the unlockable's
        /// slot and price) whose confirm node buys it. ShipInventoryUpdated's Terminal.Awake prefix then adds the unlockable
        /// <c>ship inventory</c> (always in stock, placeable, no shop node), appends a keyword named and worded
        /// <c>ship inventory</c> to the end of allKeywords and adds CompatibleNoun(keyword, ChuteBuy) to buy's nouns.
        /// Two of the five Beanies upgrades are modelled; ship inventory takes the slot after all five. ChuteBuy's text is
        /// this fixture's own (the mod's comes from its localisation).
        /// </summary>
        private static TerminalKeyword[] ShipInventoryCatalogue(StoreLookups lookups, out TerminalNode relayBuy, out TerminalNode chuteBuy)
        {
            var buy = new TerminalKeyword { name = "Buy", word = "buy", isVerb = true };
            var confirm = new TerminalKeyword { name = "Confirm", word = "confirm" };
            var deny = new TerminalKeyword { name = "Deny", word = "deny" };
            var cancelled = new TerminalNode { name = "CancelPurchase" };
            TerminalNode BuyNode(string name, string confirmName, int id, int cost, string text) => new TerminalNode
            {
                name = name, displayText = text, shipUnlockableID = id, itemCost = cost, isConfirmationNode = true, overrideOptions = true,
                terminalOptions = new[]
                {
                    new CompatibleNoun(confirm, new TerminalNode { name = confirmName, shipUnlockableID = id, itemCost = cost, buyUnlockable = true }),
                    new CompatibleNoun(deny, cancelled),
                },
            };
            TerminalKeyword Word(string name, string word) => new TerminalKeyword { name = name, word = word, defaultVerb = buy };
            StoreUnlockableFacts Upgrade(string name, int id) => new StoreUnlockableFacts(name, true, true, false, false, false, true, StoreModHint.None, id);

            lookups.Unlockables[34] = Upgrade("Floodlights", 34);
            lookups.Unlockables[35] = Upgrade("Ship Node Relay", 35);
            lookups.Unlockables[ShipInventoryId] = Upgrade("ship inventory", ShipInventoryId);
            TerminalNode floodlightsBuy = BuyNode("FloodlightsBuy", "FloodlightsBuyConfirm", 34, 100, null);
            relayBuy = BuyNode("ShipNodeRelayBuy", "ShipNodeRelayBuyConfirm", 35, 175, null);
            chuteBuy = BuyNode("ChuteBuy", "ChuteConfirm", ShipInventoryId, 60, "You have requested to order the ship inventory.\n\nPlease CONFIRM or DENY.");
            TerminalKeyword floodlights = Word("FloodlightsKeyword", "floodlights");
            TerminalKeyword relay = Word("ShipNodeRelayKeyword", "shipnoderelay");
            TerminalKeyword shipInventory = Word("ship inventory", "ship inventory");
            buy.compatibleNouns = new[]
            {
                new CompatibleNoun(floodlights, floodlightsBuy),
                new CompatibleNoun(relay, relayBuy),
                new CompatibleNoun(shipInventory, chuteBuy),
            };
            return new[] { buy, confirm, deny, floodlights, relay, shipInventory };
        }

        // One mod ship upgrade per way a noun misses vanilla's exact match, beside one vanilla reaches.
        private static TerminalKeyword[] UnparseableCatalogue(StoreLookups lookups)
        {
            var buy = new TerminalKeyword { word = "buy", isVerb = true };
            // Another command's keyword holds the word "decoy" before the upgrade's own.
            var keywords = new List<TerminalKeyword> { buy, new TerminalKeyword { word = "decoy", specialKeywordResult = new TerminalNode() } };
            var nouns = new List<CompatibleNoun>();
            void Upgrade(int id, string word, bool inAllKeywords)
            {
                lookups.Unlockables[id] = new StoreUnlockableFacts("Mod Upgrade " + id, true, true, false, false, false, true, StoreModHint.None, id);
                var keyword = new TerminalKeyword { word = word, defaultVerb = buy };
                nouns.Add(new CompatibleNoun(keyword, new TerminalNode { shipUnlockableID = id, itemCost = 100 + id, isConfirmationNode = true }));
                if (inAllKeywords)
                    keywords.Add(keyword);
            }

            Upgrade(50, "relay", true);
            Upgrade(51, "Relaytwo", true);
            Upgrade(52, "relay-three", true);
            Upgrade(53, "relay\U00010400", true);
            Upgrade(54, string.Empty, true);
            Upgrade(55, "decoy", true);
            Upgrade(56, "relayseven", false);
            buy.compatibleNouns = nouns.ToArray();
            return keywords.ToArray();
        }

        private static void ShipInventoryLoadsOwnNode()
        {
            const string row = "[1904-S3-20 ShipInventoryLoadsOwnNode]";
            var lookups = new StoreLookups();
            TerminalKeyword[] keywords = ShipInventoryCatalogue(lookups, out TerminalNode relayBuy, out TerminalNode chuteBuy);
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, lookups, StoreClassificationOverrides.Empty, entries);
            Equal(3, entries.Count, row + " Floodlights, Ship Node Relay and ship inventory are listed");
            StoreEntry chute = entries[2];
            Equal("ship inventory", chute.Name, row + " name from the unlockable");
            Equal("ship inventory", chute.Noun, row + " the noun as the mod registered it");
            Equal<string>(null, chute.SubmitText, row + " no buy text: vanilla's parse of [buy ship inventory] reaches Ship Node Relay");
            Equal(true, ReferenceEquals(chuteBuy, chute.Node), row + " Enter loads ship inventory's own buy node ChuteBuy");
            Equal(ShipInventoryId, chute.ShipUnlockableId, row + " ship inventory's unlockable slot");
            Equal(ShipInventoryId, chute.Node.shipUnlockableID, row + " the loaded node buys ship inventory");
            Equal(60, chute.Price, row + " ship inventory's price");
            Equal(60, chute.Node.itemCost, row + " the loaded node costs ship inventory's price");
            Equal(StoreEntryKind.Upgrade, chute.Kind, row + " ship inventory kind");
            Equal(true, chute.ListUnderShip, row + " ship inventory listed under SHIP");
            StoreEntry relay = entries[1];
            Equal("buy shipnoderelay", relay.SubmitText, row + " Ship Node Relay keeps its buy text");
            Equal(true, ReferenceEquals(relayBuy, relay.Node), row + " Ship Node Relay's buy node");
            Equal(175, relay.Price, row + " Ship Node Relay's price");
            Equal("buy floodlights", entries[0].SubmitText, row + " Floodlights keeps its buy text");
        }

        private static void VanillaParseReachesOwnNode()
        {
            const string row = "[1904-S3-21 VanillaParseReachesOwnNode]";
            var lookups = new StoreLookups();
            TerminalKeyword[] keywords = ShipInventoryCatalogue(lookups, out TerminalNode relayBuy, out _);
            Equal(true, ReferenceEquals(relayBuy, VanillaParse(keywords, "buy ship inventory")),
                row + " the bug: vanilla takes [ship] as the noun word, and shipnoderelay is the first keyword it starts");
            Equal(true, ReferenceEquals(relayBuy, VanillaParse(keywords, "BUY Ship-Node-Relay!")),
                row + " the model lower-cases and removes punctuation as vanilla does");
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, lookups, StoreClassificationOverrides.Empty, entries);
            RequireOwnNode(keywords, entries, row + " ship inventory catalogue");
            lookups = new StoreLookups();
            keywords = UnparseableCatalogue(lookups);
            StoreCatalog.Discover(keywords, lookups, StoreClassificationOverrides.Empty, entries);
            RequireOwnNode(keywords, entries, row + " unparseable-word catalogue");
        }

        // Every row that submits text reaches its own node through vanilla's parse of that text.
        private static void RequireOwnNode(TerminalKeyword[] keywords, List<StoreEntry> entries, string reason)
        {
            int submitted = 0;
            foreach (StoreEntry entry in entries)
            {
                if (entry.SubmitText == null)
                    continue;
                submitted++;
                Equal(true, ReferenceEquals(entry.Node, VanillaParse(keywords, entry.SubmitText)),
                    reason + ": vanilla's parse of [" + entry.SubmitText + "] loads that row's own node");
            }

            Equal(true, submitted > 0, reason + ": a row still submits its buy text");
        }

        private static void ItemAndVehicleWordsUnchanged()
        {
            const string row = "[1904-S3-23 ItemAndVehicleWordsUnchanged]";
            var keywords = new[]
            {
                new TerminalKeyword
                {
                    word = "buy", isVerb = true,
                    compatibleNouns = new[]
                    {
                        Noun("Pro-Flashlight", new TerminalNode { buyItemIndex = 0 }),
                        Noun("company cruiser", new TerminalNode { buyVehicleIndex = 0 }),
                        Noun("Survival Kit", new TerminalNode { itemCost = 138 }),
                    },
                },
            };
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, new StoreLookups(), StoreClassificationOverrides.Empty, entries);
            Equal(3, entries.Count, row + " an item, a vehicle and another buy word are listed");
            string[] submits = { "buy Pro-Flashlight", "buy company cruiser", "buy Survival Kit" };
            for (int i = 0; i < entries.Count; i++)
                Equal(submits[i], entries[i].SubmitText, row + " only ship unlockables change; this row keeps its buy text " + i);
        }

        // Mod ship upgrades bought by these buy noun words, in order; upgrades with one word share its one keyword.
        private static TerminalKeyword[] WordCatalogue(StoreLookups lookups, params (int Id, string Word)[] upgrades)
        {
            var buy = new TerminalKeyword { word = "buy", isVerb = true };
            var keywords = new List<TerminalKeyword> { buy };
            var nouns = new List<CompatibleNoun>();
            foreach ((int id, string word) in upgrades)
            {
                lookups.Unlockables[id] = new StoreUnlockableFacts("Mod Upgrade " + id, true, true, false, false, false, true, StoreModHint.None, id);
                TerminalKeyword keyword = keywords.Find(existing => !existing.isVerb && existing.word == word);
                if (keyword == null)
                {
                    keyword = new TerminalKeyword { word = word, defaultVerb = buy };
                    keywords.Add(keyword);
                }
                nouns.Add(new CompatibleNoun(keyword, new TerminalNode { shipUnlockableID = id, itemCost = 100 + id, isConfirmationNode = true }));
            }

            buy.compatibleNouns = nouns.ToArray();
            return keywords.ToArray();
        }

        private static void OneLetterWordLoadsNode()
        {
            const string row = "[1904-S3-27 OneLetterWordLoadsNode]";
            var lookups = new StoreLookups();
            TerminalKeyword[] keywords = WordCatalogue(lookups, (60, "r"), (61, "rx"));
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, lookups, StoreClassificationOverrides.Empty, entries);
            StoreEntry Find(int id) => entries.Find(entry => entry.ShipUnlockableId == id);
            Equal(2, entries.Count, row + " both upgrades are listed");
            Equal(false, ReferenceEquals(Find(60).Node, VanillaParse(keywords, "buy r")),
                row + " vanilla's ParseWord skips a one-letter word, so [buy r] never loads that row's node");
            Equal<string>(null, Find(60).SubmitText, row + " no buy text for a one-letter word");
            Equal(60, Find(60).Node.shipUnlockableID, row + " Enter loads the one-letter word's own buy node");
            Equal("buy rx", Find(61).SubmitText, row + " a two-letter word vanilla matches exactly keeps its buy text");
            Equal(true, ReferenceEquals(Find(61).Node, VanillaParse(keywords, "buy rx")),
                row + " vanilla's parse of [buy rx] loads that row's own node");
        }

        private static void SharedNounSecondLoadsNode()
        {
            const string row = "[1904-S3-28 SharedNounSecondLoadsNode]";
            var lookups = new StoreLookups();
            // Both unlockables' buy entries name the one keyword relay.
            TerminalKeyword[] keywords = WordCatalogue(lookups, (62, "relay"), (63, "relay"));
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, lookups, StoreClassificationOverrides.Empty, entries);
            StoreEntry Find(int id) => entries.Find(entry => entry.ShipUnlockableId == id);
            Equal(2, entries.Count, row + " both upgrades are listed");
            Equal(true, ReferenceEquals(Find(62).Node, VanillaParse(keywords, "buy relay")),
                row + " vanilla answers [buy relay] with the first entry naming that noun");
            Equal("buy relay", Find(62).SubmitText, row + " the first unlockable keeps its buy text");
            Equal<string>(null, Find(63).SubmitText, row + " no buy text for the second: vanilla's parse of [buy relay] orders the first");
            Equal(63, Find(63).Node.shipUnlockableID, row + " Enter loads the second unlockable's own buy node");
        }

        /// <summary>Vanilla's RemovePunctuation (Terminal.cs:1383-1394): punctuation removed, then lower-cased.</summary>
        internal static string VanillaNormalise(string typed)
        {
            var kept = new StringBuilder(typed.Length);
            foreach (char c in typed)
            {
                if (!char.IsPunctuation(c))
                    kept.Append(c);
            }

            return kept.ToString().ToLower();
        }

        /// <summary>
        /// The node vanilla's submit of <paramref name="typed"/> resolves while no prompt owns input, as
        /// Terminal.ParsePlayerSentence (Terminal.cs:1067-1248) does for a sentence that is not a radar command; null
        /// where vanilla answers with one of its error nodes or runs a terminal-object code. Vanilla's list has no null
        /// keyword or noun; the model skips them.
        /// </summary>
        internal static TerminalNode VanillaParse(TerminalKeyword[] allKeywords, string typed)
        {
            string sentence = VanillaNormalise(typed);
            string[] words = sentence.Split(" ", StringSplitOptions.RemoveEmptyEntries);
            foreach (TerminalKeyword keyword in allKeywords)
            {
                // CheckForExactSentences: the first keyword worded as the whole sentence.
                if (keyword == null || keyword.word != sentence)
                    continue;
                if (keyword.accessTerminalObjects)
                    return null;
                if (keyword.specialKeywordResult != null)
                    return keyword.specialKeywordResult;
                break;
            }

            if (words.Length > 5)
                return null;

            TerminalKeyword verb = null;
            TerminalKeyword noun = null;
            foreach (string word in words)
            {
                TerminalKeyword keyword = VanillaParseWord(allKeywords, word, verb != null);
                if (keyword == null)
                    continue;
                if (keyword.isVerb)
                {
                    if (verb != null)
                        continue;
                    verb = keyword;
                }
                else
                {
                    if (noun != null)
                        continue;
                    noun = keyword;
                }

                if (verb != null && noun != null && !noun.accessTerminalObjects)
                    break;
            }

            if (noun == null || noun.accessTerminalObjects)
                return null;
            verb ??= noun.defaultVerb;
            if (verb == null || verb.compatibleNouns == null)
                return null;
            foreach (CompatibleNoun compatible in verb.compatibleNouns)
            {
                if (compatible != null && ReferenceEquals(compatible.noun, noun))
                    return compatible.result;
            }

            return null;
        }

        /// <summary>
        /// Vanilla's ParseWord (Terminal.cs:1307-1338): the first keyword worded exactly as the token, else the first
        /// whose word starts with a prefix of it, from the token's length down to three characters. Verbs are skipped
        /// once the sentence has one.
        /// </summary>
        private static TerminalKeyword VanillaParseWord(TerminalKeyword[] allKeywords, string playerWord, bool hasGottenVerb)
        {
            const int specificityRequired = 2;
            if (playerWord.Length < specificityRequired)
                return null;

            TerminalKeyword prefixed = null;
            foreach (TerminalKeyword keyword in allKeywords)
            {
                if (keyword == null || (keyword.isVerb && hasGottenVerb))
                    continue;
                if (keyword.word == playerWord)
                    return keyword;
                if (prefixed != null)
                    continue;
                for (int length = playerWord.Length; length > specificityRequired; length--)
                {
                    if (keyword.word.StartsWith(playerWord.Substring(0, length), StringComparison.CurrentCulture))
                        prefixed = keyword;
                }
            }

            return prefixed;
        }

        private static void CheckUpgradeRow(LguUpgradeRow actual, string name, int level, int maxLevel, int nextPrice, bool maxed, string row)
        {
            Equal(name, actual.Name, row + " name");
            Equal(level, actual.Level, row + " " + name + " level");
            Equal(maxLevel, actual.MaxLevel, row + " " + name + " maximum level");
            Equal(nextPrice, actual.NextPrice, row + " " + name + " next price");
            Equal(maxed, actual.Maxed, row + " " + name + " maxed");
        }

        internal static TerminalKeyword[] Keywords()
        {
            CompatibleNoun[] nouns =
            {
                Noun("tele", new TerminalNode { shipUnlockableID = 0, buyItemIndex = 0, buyVehicleIndex = 0, itemCost = 375 }),
                Noun("transmit", new TerminalNode { shipUnlockableID = 1, itemCost = 255 }),
                Noun("JuKeBoX", new TerminalNode { shipUnlockableID = 2, itemCost = 120 }),
                Noun("suit", new TerminalNode { shipUnlockableID = 3, itemCost = 90 }),
                Noun("spade", new TerminalNode { buyItemIndex = 0, buyVehicleIndex = 0, itemCost = 999 }),
                Noun("cruiser", new TerminalNode { buyVehicleIndex = 0, itemCost = 999 }),
                Noun("tele-alias", new TerminalNode { shipUnlockableID = 0, itemCost = 1 }),
                Noun("item-alias", new TerminalNode { buyItemIndex = 0 }),
                Noun("vehicle-alias", new TerminalNode { buyVehicleIndex = 0 }),
                Noun("bundle-word", new TerminalNode()),
                Noun("unknown-unlockable", new TerminalNode { shipUnlockableID = 99 }),
                Noun("unknown-item", new TerminalNode { buyItemIndex = 99 }),
                Noun("unknown-vehicle", new TerminalNode { buyVehicleIndex = 99 }),
                new CompatibleNoun(null, new TerminalNode { buyItemIndex = 1 }),
                Noun("no-result", null),
                null,
            };
            var keywords = new List<TerminalKeyword>
            {
                null,
                new TerminalKeyword { word = "route", isVerb = true, compatibleNouns = new[] { Noun("not-a-buy", new TerminalNode { buyItemIndex = 1 }) } },
                new TerminalKeyword { word = "buy", isVerb = false, compatibleNouns = new[] { Noun("not-a-verb", new TerminalNode { buyItemIndex = 1 }) } },
                new TerminalKeyword { word = "BuY", isVerb = true, compatibleNouns = nouns },
            };
            // Vanilla's allKeywords holds each buy noun's keyword after the verbs.
            foreach (CompatibleNoun compatible in nouns)
            {
                if (compatible?.noun != null)
                    keywords.Add(compatible.noun);
            }

            return keywords.ToArray();
        }

        private static CompatibleNoun Noun(string word, TerminalNode node)
            => new CompatibleNoun(new TerminalKeyword { word = word }, node);

        private static void Equal<T>(T expected, T actual, string reason)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(reason + "\nExpected: " + expected + "\nActual: " + actual);
        }

        internal sealed class StoreLookups : IStoreLookups
        {
            internal readonly Dictionary<int, StoreUnlockableFacts> Unlockables = new Dictionary<int, StoreUnlockableFacts>
            {
                { 0, new StoreUnlockableFacts("Teleporter", true, true, false, false, false, true) },
                { 1, new StoreUnlockableFacts("Signal Translator", false, false, false, false, false, true) },
                { 2, new StoreUnlockableFacts("Vintage Record Player", false, true, false, false, false, true) },
                { 3, new StoreUnlockableFacts(null, true, false, true, false, false, true) },
            };

            public bool TryGetUnlockable(int unlockableId, TerminalNode node, out StoreUnlockableFacts facts)
                => Unlockables.TryGetValue(unlockableId, out facts);

            public bool TryGetItem(int buyItemIndex, out StoreItemFacts facts)
            {
                facts = new StoreItemFacts("Shovel", 30);
                return buyItemIndex == 0 || buyItemIndex == 1;
            }

            public bool TryGetVehicle(int buyVehicleIndex, TerminalNode node, out StoreVehicleFacts facts)
            {
                facts = new StoreVehicleFacts("Company Cruiser", 400);
                return buyVehicleIndex == 0;
            }

            // The game's unlockable list for the shop-node pass: its length, each shop node and the starting ones.
            internal int Count;
            internal readonly Dictionary<int, TerminalNode> ShopNodes = new Dictionary<int, TerminalNode>();
            internal readonly HashSet<int> AlreadyUnlocked = new HashSet<int>();

            public int UnlockableCount => Count;

            public bool TryGetShopNode(int unlockableId, out TerminalNode shopNode, out bool alreadyUnlocked)
            {
                ShopNodes.TryGetValue(unlockableId, out shopNode);
                alreadyUnlocked = AlreadyUnlocked.Contains(unlockableId);
                return unlockableId >= 0 && unlockableId < Count;
            }
        }
    }

    internal class FakeUpgradeFacts
    {
        public string Name { get; set; }
        public int[] Prices { get; set; } = Array.Empty<int>();
        public int UnlockPrice { get; set; }
        public bool Unlocked { get; set; }
        public int MaxUpgrade { get; set; }
        public int CurrentUpgrade { get; set; }
        public bool Visible { get; set; }
    }

    internal sealed class FakeUpgradeNode : FakeUpgradeFacts
    {
        internal bool ThrowOnPrice;

        public int GetCurrentPrice()
        {
            if (ThrowOnPrice)
                throw new InvalidOperationException("Simulated optional API failure");
            if (Unlocked && CurrentUpgrade >= MaxUpgrade)
                return int.MaxValue;
            return Unlocked && CurrentUpgrade >= 0 ? Prices[CurrentUpgrade] : UnlockPrice;
        }
    }

    internal static class FakeUpgradeApi
    {
        internal static readonly List<FakeUpgradeNode> Nodes = new List<FakeUpgradeNode>();
        public static List<FakeUpgradeNode> GetUpgradeNodes() => Nodes;
    }

    internal static class MissingPriceUpgradeApi
    {
        public static List<FakeUpgradeFacts> GetUpgradeNodes() => new List<FakeUpgradeFacts>();
    }
}
