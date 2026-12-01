using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Store;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class StoreClassificationChecks
    {
        internal static void Run()
        {
            var failures = new List<string>();
            Check("[1560-S4-R1 VanillaUpgrade]", VanillaUpgrade, failures);
            Check("[1560-S4-R2 VanillaDecor]", VanillaDecor, failures);
            Check("[1560-S4-R3 Suit]", Suit, failures);
            Check("[1560-S4-R4 Vehicle]", Vehicle, failures);
            Check("[1560-S4-R5 Item]", Item, failures);
            Check("[1560-S4-R6 LethalLibShipUpgrade]", LethalLibShipUpgrade, failures);
            Check("[1560-S4-R7 LethalLibDecor]", LethalLibDecor, failures);
            Check("[1560-S4-R8 OtherNoun]", OtherNoun, failures);
            Check("[1560-S4-R9 UnknownPlaceable]", UnknownPlaceable, failures);
            Check("[1560-S4-R10 UnknownNotPlaceable]", UnknownNotPlaceable, failures);
            Check("[1560-S4-R11 NegativePriceDropped]", NegativePriceDropped, failures);
            Check("[1560-S4-R12 OverrideHide]", OverrideHide, failures);
            Check("[1560-S4-R13 OverrideFurnitureOnUpgrade]", OverrideFurnitureOnUpgrade, failures);
            Check("[1560-S4-R14 PassThroughUnchanged]", PassThroughUnchanged, failures);
            Check("[1560-S4-R15 LethalLibReflection]", LethalLibReflection, failures);
            Check("[1560-S4-R16 OverrideUpgradeOnFurniture]", OverrideUpgradeOnFurniture, failures);
            Check("[1878-B3-01 BeaniesUpgradesUnderShip]", BeaniesUpgradesUnderShip, failures);
            Check("[1878-B3-02 CctvTerminalUnderShip]", CctvTerminalUnderShip, failures);
            Check("[1878-B3-03 VanillaUpgradesStaySystems]", VanillaUpgradesStaySystems, failures);
            Check("[1878-B3-04 ModFurnitureUnchanged]", ModFurnitureUnchanged, failures);
            Check("[1878-B3-05 OverrideUpgradeKeepsSystems]", OverrideUpgradeKeepsSystems, failures);
            Check("[1878-B3-06 OverrideFurnitureOnModUpgrade]", OverrideFurnitureOnModUpgrade, failures);
            Check("[1878-B3-07 OverrideHideOnModUpgrade]", OverrideHideOnModUpgrade, failures);
            Check("[1878-B3-08 LethalLibShipUpgradeUnderShip]", LethalLibShipUpgradeUnderShip, failures);
            Check("[1878-B3-15 TranslatedVanillaStaysSystems]", TranslatedVanillaStaysSystems, failures);
            if (failures.Count > 0)
                throw new Exception(string.Join(Environment.NewLine, failures));
        }

        private static void Check(string row, Action test, List<string> failures)
        {
            try
            {
                test();
                Console.WriteLine(row + " PASS");
            }
            catch (Exception exception)
            {
                failures.Add(row + " FAIL: " + exception.GetBaseException().Message);
            }
        }

        private static void VanillaUpgrade()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[0] = new StoreUnlockableFacts("Teleporter", true, true, false, false, false, true, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(Noun("teleporter", new TerminalNode { shipUnlockableID = 0, itemCost = 375 }));
            RequireEntry(Discover(keywords, lookups), "teleporter", StoreEntryKind.Upgrade);
        }

        private static void VanillaDecor()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[1] = new StoreUnlockableFacts("Record Player", false, true, false, true, true, false, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(Noun("record-player", new TerminalNode { shipUnlockableID = 1, itemCost = 120 }));
            RequireEntry(Discover(keywords, lookups), "record-player", StoreEntryKind.Furniture);
        }

        private static void Suit()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[2] = new StoreUnlockableFacts(null, true, false, true, false, false, true, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(Noun("suit", new TerminalNode { shipUnlockableID = 2, itemCost = 90 }));
            RequireEntry(Discover(keywords, lookups), "suit", StoreEntryKind.Furniture);
        }

        private static void Vehicle()
        {
            var lookups = new StoreLookups();
            lookups.Vehicles[0] = new StoreVehicleFacts("Company Cruiser", 400);
            TerminalKeyword[] keywords = BuyNouns(Noun("cruiser", new TerminalNode { buyVehicleIndex = 0, itemCost = 999 }));
            RequireEntry(Discover(keywords, lookups), "cruiser", StoreEntryKind.Vehicle);
        }

        private static void Item()
        {
            var lookups = new StoreLookups();
            lookups.Items[0] = new StoreItemFacts("Shovel", 30);
            TerminalKeyword[] keywords = BuyNouns(Noun("shovel", new TerminalNode { buyItemIndex = 0, itemCost = 999 }));
            RequireEntry(Discover(keywords, lookups), "shovel", StoreEntryKind.Item);
        }

        private static void LethalLibShipUpgrade()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[3] = new StoreUnlockableFacts("Mod Upgrade", false, true, false, false, false, true, StoreModHint.ShipUpgrade);
            TerminalKeyword[] keywords = BuyNouns(Noun("mod-upgrade", new TerminalNode { shipUnlockableID = 3, itemCost = 215 }));
            RequireEntry(Discover(keywords, lookups), "mod-upgrade", StoreEntryKind.Upgrade);
        }

        private static void LethalLibDecor()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[4] = new StoreUnlockableFacts("Mod Decor", true, true, false, false, false, true, StoreModHint.Decor);
            TerminalKeyword[] keywords = BuyNouns(Noun("mod-decor", new TerminalNode { shipUnlockableID = 4, itemCost = 145 }));
            RequireEntry(Discover(keywords, lookups), "mod-decor", StoreEntryKind.Furniture);
        }

        private static void OtherNoun()
        {
            var lookups = new StoreLookups();
            var node = new TerminalNode { shipUnlockableID = -1, buyItemIndex = -1, buyVehicleIndex = -1, itemCost = 0 };
            TerminalKeyword[] keywords = BuyNouns(Noun("lategame-app", node));
            StoreEntry entry = RequireEntry(Discover(keywords, lookups), "lategame-app", StoreEntryKind.Item);
            Equal("lategame-app", entry.Name, "noun 'lategame-app' Name");
            Equal(0, entry.Price, "noun 'lategame-app' Price");
            Equal(true, entry.InStock, "noun 'lategame-app' InStock");
            Equal(false, entry.Owned, "noun 'lategame-app' Owned");
            Equal(false, entry.InStorage, "noun 'lategame-app' InStorage");
            Equal("buy lategame-app", entry.SubmitText, "noun 'lategame-app' SubmitText");
            Equal(-1, entry.ShipUnlockableId, "noun 'lategame-app' ShipUnlockableId");
            Equal(-1, entry.BuyItemIndex, "noun 'lategame-app' BuyItemIndex");
            Equal(-1, entry.BuyVehicleIndex, "noun 'lategame-app' BuyVehicleIndex");
            Equal(true, ReferenceEquals(node, entry.Node), "noun 'lategame-app' Node reference");
        }

        private static void UnknownPlaceable()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[5] = new StoreUnlockableFacts("Unknown Mod Furniture", false, true, false, true, false, true, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(Noun("mystery-furniture", new TerminalNode { shipUnlockableID = 5, itemCost = 80 }));
            RequireEntry(Discover(keywords, lookups), "mystery-furniture", StoreEntryKind.Furniture);
        }

        private static void UnknownNotPlaceable()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[6] = new StoreUnlockableFacts("Unknown Mod Upgrade", false, false, false, false, false, false, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(Noun("mystery-upgrade", new TerminalNode { shipUnlockableID = 6, itemCost = 160 }));
            RequireEntry(Discover(keywords, lookups), "mystery-upgrade", StoreEntryKind.Upgrade);
        }

        private static void NegativePriceDropped()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[7] = new StoreUnlockableFacts("Cupboard", false, true, false, true, false, true, StoreModHint.None);
            lookups.Unlockables[8] = new StoreUnlockableFacts("Table", false, true, false, true, false, true, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(
                Noun("not-for-sale", new TerminalNode { shipUnlockableID = 7, itemCost = -1 }),
                Noun("table", new TerminalNode { shipUnlockableID = 8, itemCost = 60 }));
            List<StoreEntry> entries = Discover(keywords, lookups);
            RequireAbsent(entries, "not-for-sale");
            RequireEntry(entries, "table", StoreEntryKind.Furniture);
        }

        private static void OverrideHide()
        {
            var lookups = new StoreLookups();
            lookups.Items[0] = new StoreItemFacts("Shovel", 30);
            lookups.Items[1] = new StoreItemFacts("Walkie-talkie", 12);
            TerminalKeyword[] keywords = BuyNouns(
                Noun("shovel", new TerminalNode { buyItemIndex = 0, itemCost = 999 }),
                Noun("walkie-talkie", new TerminalNode { buyItemIndex = 1, itemCost = 999 }));
            List<StoreEntry> entries = Discover(keywords, lookups, StoreClassificationOverrides.Parse("Shovel=Hide"));
            RequireAbsent(entries, "shovel");
            RequireEntry(entries, "walkie-talkie", StoreEntryKind.Item);
        }

        private static void OverrideFurnitureOnUpgrade()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[0] = new StoreUnlockableFacts("Teleporter", true, true, false, false, false, true, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(Noun("teleporter", new TerminalNode { shipUnlockableID = 0, itemCost = 375 }));
            List<StoreEntry> entries = Discover(keywords, lookups, StoreClassificationOverrides.Parse("Teleporter=Furniture"));
            RequireEntry(entries, "teleporter", StoreEntryKind.Furniture);
        }

        private static void PassThroughUnchanged()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[0] = new StoreUnlockableFacts("Teleporter", true, true, false, false, false, true, StoreModHint.None);
            lookups.Unlockables[1] = new StoreUnlockableFacts("Record Player", false, true, false, true, true, false, StoreModHint.None);
            lookups.Unlockables[2] = new StoreUnlockableFacts(null, true, false, true, false, false, true, StoreModHint.None);
            lookups.Unlockables[3] = new StoreUnlockableFacts("Mod Upgrade", false, true, false, false, false, true, StoreModHint.ShipUpgrade);
            lookups.Unlockables[4] = new StoreUnlockableFacts("Mod Decor", true, true, false, false, false, true, StoreModHint.Decor);
            lookups.Unlockables[5] = new StoreUnlockableFacts("Unknown Mod Furniture", false, true, false, true, false, true, StoreModHint.None);
            lookups.Unlockables[6] = new StoreUnlockableFacts("Unknown Mod Upgrade", false, false, false, false, false, false, StoreModHint.None);
            lookups.Unlockables[7] = new StoreUnlockableFacts("Cupboard", false, true, false, true, false, true, StoreModHint.None);
            lookups.Unlockables[8] = new StoreUnlockableFacts("Table", false, true, false, true, false, true, StoreModHint.None);
            lookups.Items[0] = new StoreItemFacts("Shovel", 30);
            lookups.Items[1] = new StoreItemFacts("Walkie-talkie", 12);
            lookups.Vehicles[0] = new StoreVehicleFacts("Company Cruiser", 400);
            TerminalKeyword[] keywords = BuyNouns(
                Noun("teleporter", new TerminalNode { shipUnlockableID = 0, itemCost = 375 }),
                Noun("record-player", new TerminalNode { shipUnlockableID = 1, itemCost = 120 }),
                Noun("suit", new TerminalNode { shipUnlockableID = 2, itemCost = 90 }),
                Noun("cruiser", new TerminalNode { buyVehicleIndex = 0, itemCost = 999 }),
                Noun("shovel", new TerminalNode { buyItemIndex = 0, itemCost = 999 }),
                Noun("mod-upgrade", new TerminalNode { shipUnlockableID = 3, itemCost = 215 }),
                Noun("mod-decor", new TerminalNode { shipUnlockableID = 4, itemCost = 145 }),
                Noun("lategame-app", new TerminalNode { shipUnlockableID = -1, buyItemIndex = -1, buyVehicleIndex = -1, itemCost = 0 }),
                Noun("mystery-furniture", new TerminalNode { shipUnlockableID = 5, itemCost = 80 }),
                Noun("mystery-upgrade", new TerminalNode { shipUnlockableID = 6, itemCost = 160 }),
                Noun("not-for-sale", new TerminalNode { shipUnlockableID = 7, itemCost = -1 }),
                Noun("table", new TerminalNode { shipUnlockableID = 8, itemCost = 60 }),
                Noun("walkie-talkie", new TerminalNode { buyItemIndex = 1, itemCost = 999 }));
            StoreClassificationOverrides overrides = StoreClassificationOverrides.Parse("Shovel=Hide, Teleporter=Furniture");
            CompareLegacy(keywords, lookups, overrides, "R1-R13 catalogue");
            CompareLegacy(StoreCatalogChecks.Keywords(), new StoreCatalogChecks.StoreLookups(), overrides, "S5 catalogue");
        }

        private static void CompareLegacy(TerminalKeyword[] keywords, IStoreLookups lookups,
            StoreClassificationOverrides overrides, string catalogue)
        {
            var legacy = new List<StoreEntry>();
            LegacyStoreCatalogFixture.Discover(keywords, lookups, overrides, legacy);
            List<StoreEntry> entries = Discover(keywords, lookups, overrides);
            Equal(true, legacy.Count > 0, catalogue + " legacy entries exist");
            int legacyIndex = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                StoreEntry actual = entries[i];
                if (actual.ShipUnlockableId < 0 && actual.BuyItemIndex < 0 && actual.BuyVehicleIndex < 0)
                {
                    string other = catalogue + " noun '" + actual.Noun + "' ";
                    Equal(-1, actual.ShipUnlockableId, other + "ShipUnlockableId");
                    Equal(-1, actual.BuyItemIndex, other + "BuyItemIndex");
                    Equal(-1, actual.BuyVehicleIndex, other + "BuyVehicleIndex");
                    continue;
                }

                Equal(true, legacyIndex < legacy.Count, catalogue + " noun '" + actual.Noun + "' legacy presence");
                StoreEntry expected = legacy[legacyIndex++];
                string reason = catalogue + " noun '" + expected.Noun + "' ";
                Equal(expected.Name, actual.Name, reason + "Name");
                Equal(expected.Noun, actual.Noun, reason + "Noun");
                // #1904: an unlockable whose noun vanilla's parser cannot match exactly is bought through its node, not its text.
                string submitText = expected.ShipUnlockableId >= 0 && !ParsesExactly(keywords, NounFor(keywords, expected))
                    ? null
                    : expected.SubmitText;
                Equal(submitText, actual.SubmitText, reason + "SubmitText");
                Equal(expected.Price, actual.Price, reason + "Price");
                Equal(expected.Owned, actual.Owned, reason + "Owned");
                Equal(expected.InStorage, actual.InStorage, reason + "InStorage");
                Equal(expected.InStock, actual.InStock, reason + "InStock");
                Equal(expected.ShipUnlockableId, actual.ShipUnlockableId, reason + "ShipUnlockableId");
                Equal(expected.BuyItemIndex, actual.BuyItemIndex, reason + "BuyItemIndex");
                Equal(expected.BuyVehicleIndex, actual.BuyVehicleIndex, reason + "BuyVehicleIndex");
                Equal(true, ReferenceEquals(expected.Node, actual.Node), reason + "Node reference");
            }

            if (legacyIndex < legacy.Count)
                throw new InvalidOperationException(catalogue + " noun '" + legacy[legacyIndex].Noun + "' presence\nExpected: listed\nActual: absent");
        }

        /// <summary>
        /// #1904's parse-safe rule in vanilla's own terms: vanilla's normalisation leaves the noun's word one unchanged
        /// token, and the first keyword in allKeywords worded so is the noun itself.
        /// </summary>
        private static bool ParsesExactly(TerminalKeyword[] keywords, TerminalKeyword noun)
        {
            if (noun == null || noun.word == null)
                return false;
            string[] tokens = StoreCatalogChecks.VanillaNormalise(noun.word).Split(" ", StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 1 || tokens[0] != noun.word)
                return false;
            foreach (TerminalKeyword keyword in keywords)
            {
                if (keyword != null && keyword.word == noun.word)
                    return ReferenceEquals(keyword, noun);
            }

            return false;
        }

        // The buy noun the legacy entry was discovered from.
        private static TerminalKeyword NounFor(TerminalKeyword[] keywords, StoreEntry entry)
        {
            foreach (CompatibleNoun compatible in LegacyStoreCatalogFixture.FindBuyVerb(keywords).compatibleNouns)
            {
                if (compatible != null && compatible.noun != null && ReferenceEquals(compatible.result, entry.Node))
                    return compatible.noun;
            }

            return null;
        }

        private static void LethalLibReflection()
        {
            object upgrade = new string('u', 3);
            object equalUpgrade = new string('u', 3);
            object decor = new object();
            object none = new object();
            List<LethalLib.Modules.RegisteredUnlockable> previous = LethalLib.Modules.Unlockables.registeredUnlockables;
            try
            {
                LethalLib.Modules.Unlockables.registeredUnlockables = new List<LethalLib.Modules.RegisteredUnlockable>
                {
                    new LethalLib.Modules.RegisteredUnlockable { unlockable = upgrade, StoreType = LethalLib.Modules.StoreType.ShipUpgrade },
                    new LethalLib.Modules.RegisteredUnlockable { unlockable = decor, StoreType = LethalLib.Modules.StoreType.Decor },
                    new LethalLib.Modules.RegisteredUnlockable { unlockable = none, StoreType = LethalLib.Modules.StoreType.None },
                };
                LethalLibStoreHints hints = LethalLibStoreHints.Load(typeof(LethalLib.Modules.Unlockables));
                Equal(true, hints.Readable, "registeredUnlockables Readable");
                Equal(StoreModHint.ShipUpgrade, hints.Lookup(upgrade), "registered upgrade identity hint");
                Equal(StoreModHint.Decor, hints.Lookup(decor), "registered decor identity hint");
                Equal(StoreModHint.None, hints.Lookup(none), "registered None hint");
                Equal(StoreModHint.None, hints.Lookup(equalUpgrade), "equal-content distinct object hint");
                Equal(StoreModHint.None, hints.Lookup(null), "null unlockable hint");

                LethalLibStoreHints absent = LethalLibStoreHints.Load(null);
                Equal(true, absent.Readable, "absent LethalLib Readable");
                Equal(StoreModHint.None, absent.Lookup(upgrade), "absent LethalLib upgrade hint");
                Equal(StoreModHint.None, absent.Lookup(decor), "absent LethalLib decor hint");
                LethalLibStoreHints unreadable = LethalLibStoreHints.Load(typeof(LethalLib.Modules.UnlockablesWithoutFields));
                Equal(false, unreadable.Readable, "missing registeredUnlockables Readable");
                Equal(StoreModHint.None, unreadable.Lookup(upgrade), "missing registeredUnlockables hint");
                LethalLibStoreHints emptyUnreadable = LethalLibStoreHints.Load(typeof(LethalLib.Modules.UnlockablesWithEmptyUnreadableList));
                Equal(false, emptyUnreadable.Readable, "empty list with unreadable element type Readable");
                Equal(StoreModHint.None, emptyUnreadable.Lookup(upgrade), "empty list with unreadable element type hint");

                var lookups = new StoreLookups();
                lookups.Unlockables[0] = new StoreUnlockableFacts("Hint Upgrade", false, true, false, false, false, true, hints.Lookup(upgrade));
                lookups.Unlockables[1] = new StoreUnlockableFacts("Hint Decor", true, true, false, false, false, true, hints.Lookup(decor));
                lookups.Unlockables[2] = new StoreUnlockableFacts("Hint None", false, true, false, false, false, true, hints.Lookup(none));
                lookups.Unlockables[3] = new StoreUnlockableFacts("Equal Content", false, true, false, false, false, true, hints.Lookup(equalUpgrade));
                TerminalKeyword[] keywords = BuyNouns(
                    Noun("hint-upgrade", new TerminalNode { shipUnlockableID = 0, itemCost = 100 }),
                    Noun("hint-decor", new TerminalNode { shipUnlockableID = 1, itemCost = 100 }),
                    Noun("hint-none", new TerminalNode { shipUnlockableID = 2, itemCost = 100 }),
                    Noun("hint-equal-content", new TerminalNode { shipUnlockableID = 3, itemCost = 100 }));
                List<StoreEntry> entries = Discover(keywords, lookups);
                RequireEntry(entries, "hint-upgrade", StoreEntryKind.Upgrade);
                RequireEntry(entries, "hint-decor", StoreEntryKind.Furniture);
                RequireEntry(entries, "hint-none", StoreEntryKind.Furniture);
                RequireEntry(entries, "hint-equal-content", StoreEntryKind.Furniture);
            }
            finally
            {
                LethalLib.Modules.Unlockables.registeredUnlockables = previous;
            }
        }

        private static void OverrideUpgradeOnFurniture()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[1] = new StoreUnlockableFacts("Record Player", false, true, false, true, true, false, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(
                Noun("record-player", new TerminalNode { shipUnlockableID = 1, itemCost = 120 }),
                Noun("bundle-word", new TerminalNode { shipUnlockableID = -1, buyItemIndex = -1, buyVehicleIndex = -1, itemCost = 0 }));
            List<StoreEntry> entries = Discover(keywords, lookups, StoreClassificationOverrides.Parse("Record Player=Upgrade,bundle-word=Upgrade"));
            RequireEntry(entries, "record-player", StoreEntryKind.Upgrade);
            RequireEntry(entries, "bundle-word", StoreEntryKind.Upgrade);
        }

        // Beanies Ship Upgrades 1.0.0 as LethalLevelLoader 1.7.13 registers it: five type-1 unlockables, always in
        // stock and placeable, no LethalLib StoreType, each with a buy noun of its name lower-cased without spaces.
        private static readonly (string Name, string Noun, int Price)[] Beanies =
        {
            ("Floodlights", "floodlights", 100),
            ("Ship Node Relay", "shipnoderelay", 175),
            ("Healing Gas Dispenser", "healinggasdispenser", 500),
            ("Energy Discharge System", "energydischargesystem", 400),
            ("Fumigator", "fumigator", 475),
        };

        private static TerminalKeyword[] BeaniesCatalogue(StoreLookups lookups)
        {
            var nouns = new CompatibleNoun[Beanies.Length];
            for (int i = 0; i < Beanies.Length; i++)
            {
                // LLL appends each one after the 34 vanilla unlockables.
                int id = 34 + i;
                lookups.Unlockables[id] = new StoreUnlockableFacts(Beanies[i].Name, true, true, false, false, false, true, StoreModHint.None);
                nouns[i] = Noun(Beanies[i].Noun, new TerminalNode
                {
                    shipUnlockableID = id, itemCost = Beanies[i].Price, isConfirmationNode = true, overrideOptions = true,
                });
            }

            return BuyNouns(nouns);
        }

        private static void BeaniesUpgradesUnderShip()
        {
            var lookups = new StoreLookups();
            List<StoreEntry> entries = Discover(BeaniesCatalogue(lookups), lookups);
            Equal(Beanies.Length, entries.Count, "Beanies entry count");
            foreach ((string name, string noun, int price) in Beanies)
            {
                StoreEntry entry = RequireEntry(entries, noun, StoreEntryKind.Upgrade, listUnderShip: true);
                Equal(name, entry.Name, "noun '" + noun + "' Name");
                Equal(price, entry.Price, "noun '" + noun + "' Price");
                Equal("buy " + noun, entry.SubmitText, "noun '" + noun + "' SubmitText");
            }
        }

        private static void CctvTerminalUnderShip()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[34] = new StoreUnlockableFacts("CCTV Terminal", true, true, false, false, false, true, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(Noun("cctv", new TerminalNode { shipUnlockableID = 34, itemCost = 200 }));
            RequireEntry(Discover(keywords, lookups), "cctv", StoreEntryKind.Upgrade, listUnderShip: true);
        }

        private static void VanillaUpgradesStaySystems()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[4] = new StoreUnlockableFacts("Cozy lights", false, false, false, false, false, true, StoreModHint.None);
            lookups.Unlockables[5] = new StoreUnlockableFacts("Teleporter", true, true, false, false, false, true, StoreModHint.None);
            lookups.Unlockables[17] = new StoreUnlockableFacts("Signal translator", true, true, false, false, false, true, StoreModHint.None);
            lookups.Unlockables[18] = new StoreUnlockableFacts("Loud horn", true, true, false, false, false, true, StoreModHint.None);
            lookups.Unlockables[19] = new StoreUnlockableFacts(" inverse TELEPORTER ", true, true, false, false, false, true, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(
                Noun("cozy lights", new TerminalNode { shipUnlockableID = 4, itemCost = 140 }),
                Noun("teleporter", new TerminalNode { shipUnlockableID = 5, itemCost = 375 }),
                Noun("signal translator", new TerminalNode { shipUnlockableID = 17, itemCost = 255 }),
                Noun("loud horn", new TerminalNode { shipUnlockableID = 18, itemCost = 100 }),
                Noun("inverse", new TerminalNode { shipUnlockableID = 19, itemCost = 425 }));
            List<StoreEntry> entries = Discover(keywords, lookups);
            foreach (string noun in new[] { "cozy lights", "teleporter", "signal translator", "loud horn", "inverse" })
                RequireEntry(entries, noun, StoreEntryKind.Upgrade, listUnderShip: false);
        }

        // A translation mod renames the game's own unlockables; the first 34 list slots stay vanilla (SYSTEMS).
        private static void TranslatedVanillaStaysSystems()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[5] = new StoreUnlockableFacts("Teletransportador", true, true, false, false, false, true,
                StoreModHint.None, unlockableId: 5);
            lookups.Unlockables[40] = new StoreUnlockableFacts("Teletransportador", true, true, false, false, false, true,
                StoreModHint.None, unlockableId: 40);
            TerminalKeyword[] keywords = BuyNouns(
                Noun("teletransportador", new TerminalNode { shipUnlockableID = 5, itemCost = 375 }),
                Noun("modded-copy", new TerminalNode { shipUnlockableID = 40, itemCost = 375 }));
            List<StoreEntry> entries = Discover(keywords, lookups);
            RequireEntry(entries, "teletransportador", StoreEntryKind.Upgrade, listUnderShip: false);
            RequireEntry(entries, "modded-copy", StoreEntryKind.Upgrade, listUnderShip: true);
        }

        private static void ModFurnitureUnchanged()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[34] = new StoreUnlockableFacts("Mod Rug", false, true, false, false, false, true, StoreModHint.None);
            TerminalKeyword[] keywords = BuyNouns(Noun("mod-rug", new TerminalNode { shipUnlockableID = 34, itemCost = 40 }));
            RequireEntry(Discover(keywords, lookups), "mod-rug", StoreEntryKind.Furniture, listUnderShip: false);
        }

        private static void OverrideUpgradeKeepsSystems()
        {
            var lookups = new StoreLookups();
            List<StoreEntry> entries = Discover(BeaniesCatalogue(lookups), lookups, StoreClassificationOverrides.Parse("Floodlights=Upgrade"));
            RequireEntry(entries, "floodlights", StoreEntryKind.Upgrade, listUnderShip: false);
            RequireEntry(entries, "fumigator", StoreEntryKind.Upgrade, listUnderShip: true);
        }

        private static void OverrideFurnitureOnModUpgrade()
        {
            var lookups = new StoreLookups();
            List<StoreEntry> entries = Discover(BeaniesCatalogue(lookups), lookups, StoreClassificationOverrides.Parse("Fumigator=Furniture"));
            RequireEntry(entries, "fumigator", StoreEntryKind.Furniture, listUnderShip: false);
            RequireEntry(entries, "floodlights", StoreEntryKind.Upgrade, listUnderShip: true);
        }

        private static void OverrideHideOnModUpgrade()
        {
            var lookups = new StoreLookups();
            List<StoreEntry> entries = Discover(BeaniesCatalogue(lookups), lookups, StoreClassificationOverrides.Parse("Fumigator=Hide"));
            RequireAbsent(entries, "fumigator");
            Equal(Beanies.Length - 1, entries.Count, "entries left after hiding Fumigator");
            RequireEntry(entries, "floodlights", StoreEntryKind.Upgrade, listUnderShip: true);
        }

        private static void LethalLibShipUpgradeUnderShip()
        {
            var lookups = new StoreLookups();
            lookups.Unlockables[34] = new StoreUnlockableFacts("Mod Upgrade", false, true, false, false, false, true, StoreModHint.ShipUpgrade);
            TerminalKeyword[] keywords = BuyNouns(Noun("mod-upgrade", new TerminalNode { shipUnlockableID = 34, itemCost = 215 }));
            RequireEntry(Discover(keywords, lookups), "mod-upgrade", StoreEntryKind.Upgrade, listUnderShip: true);
        }

        // Vanilla's allKeywords holds each noun keyword after the verb, so its parser can match the noun (#1904).
        private static TerminalKeyword[] BuyNouns(params CompatibleNoun[] nouns)
        {
            var keywords = new List<TerminalKeyword> { new TerminalKeyword { word = "buy", isVerb = true, compatibleNouns = nouns } };
            foreach (CompatibleNoun compatible in nouns)
                keywords.Add(compatible.noun);
            return keywords.ToArray();
        }

        private static CompatibleNoun Noun(string word, TerminalNode node)
            => new CompatibleNoun(new TerminalKeyword { word = word }, node);

        private static List<StoreEntry> Discover(TerminalKeyword[] keywords, IStoreLookups lookups,
            StoreClassificationOverrides overrides = null)
        {
            var entries = new List<StoreEntry>();
            StoreCatalog.Discover(keywords, lookups, overrides ?? StoreClassificationOverrides.Empty, entries);
            return entries;
        }

        private static StoreEntry RequireEntry(List<StoreEntry> entries, string noun, StoreEntryKind kind)
        {
            StoreEntry entry = FindEntry(entries, noun);
            Equal(true, entry != null, "noun '" + noun + "' presence");
            Equal(kind, entry.Kind, "noun '" + noun + "' Kind");
            return entry;
        }

        private static StoreEntry RequireEntry(List<StoreEntry> entries, string noun, StoreEntryKind kind, bool listUnderShip)
        {
            StoreEntry entry = RequireEntry(entries, noun, kind);
            Equal(listUnderShip, entry.ListUnderShip, "noun '" + noun + "' listed under SHIP");
            return entry;
        }

        private static void RequireAbsent(List<StoreEntry> entries, string noun)
            => Equal(false, FindEntry(entries, noun) != null, "noun '" + noun + "' presence");

        private static StoreEntry FindEntry(List<StoreEntry> entries, string noun)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(noun, entries[i].Noun, StringComparison.Ordinal))
                    return entries[i];
            }

            return null;
        }

        private static void Equal<T>(T expected, T actual, string reason)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(reason + "\nExpected: " + expected + "\nActual: " + actual);
        }

        private sealed class StoreLookups : IStoreLookups
        {
            internal readonly Dictionary<int, StoreUnlockableFacts> Unlockables = new Dictionary<int, StoreUnlockableFacts>();
            internal readonly Dictionary<int, StoreItemFacts> Items = new Dictionary<int, StoreItemFacts>();
            internal readonly Dictionary<int, StoreVehicleFacts> Vehicles = new Dictionary<int, StoreVehicleFacts>();

            public bool TryGetUnlockable(int unlockableId, TerminalNode node, out StoreUnlockableFacts facts)
                => Unlockables.TryGetValue(unlockableId, out facts);

            public bool TryGetItem(int buyItemIndex, out StoreItemFacts facts)
                => Items.TryGetValue(buyItemIndex, out facts);

            public bool TryGetVehicle(int buyVehicleIndex, TerminalNode node, out StoreVehicleFacts facts)
                => Vehicles.TryGetValue(buyVehicleIndex, out facts);

            // Every row here sells through buy nouns; no unlockable is sold only through its shop node.
            public int UnlockableCount => 0;

            public bool TryGetShopNode(int unlockableId, out TerminalNode shopNode, out bool alreadyUnlocked)
            {
                shopNode = null;
                alreadyUnlocked = false;
                return false;
            }
        }
    }

    // Pre-#1560 rule, kept as a test fixture only (S4 R14).
    internal static class LegacyStoreCatalogFixture
    {
        internal const string BuyVerb = "buy";

        internal static TerminalKeyword FindBuyVerb(TerminalKeyword[] allKeywords)
        {
            if (allKeywords == null)
                return null;

            for (int i = 0; i < allKeywords.Length; i++)
            {
                TerminalKeyword keyword = allKeywords[i];
                if (keyword != null && keyword.isVerb && string.Equals(keyword.word, BuyVerb, StringComparison.OrdinalIgnoreCase))
                    return keyword;
            }

            return null;
        }

        internal static StoreEntryKind ClassifyUnlockable(in StoreUnlockableFacts facts)
        {
            if (facts.IsSuit)
                return StoreEntryKind.Furniture;
            return facts.AlwaysInStock || !facts.Placeable ? StoreEntryKind.Upgrade : StoreEntryKind.Furniture;
        }

        internal static void Discover(TerminalKeyword[] allKeywords, IStoreLookups lookups,
            StoreClassificationOverrides overrides, List<StoreEntry> into)
        {
            into.Clear();
            TerminalKeyword buy = FindBuyVerb(allKeywords);
            if (buy == null || buy.compatibleNouns == null)
                return;

            var unlockables = new HashSet<int>();
            var items = new HashSet<int>();
            var vehicles = new HashSet<int>();
            CompatibleNoun[] nouns = buy.compatibleNouns;
            for (int i = 0; i < nouns.Length; i++)
            {
                CompatibleNoun compatible = nouns[i];
                if (compatible == null || compatible.noun == null || compatible.result == null)
                    continue;

                TerminalNode node = compatible.result;
                string noun = compatible.noun.word;
                string name;
                StoreEntryKind kind;
                int price;
                bool owned = false;
                bool inStorage = false;
                bool inStock = true;
                int unlockableId = -1;
                int itemIndex = -1;
                int vehicleIndex = -1;
                if (node.shipUnlockableID >= 0)
                {
                    if (!unlockables.Add(node.shipUnlockableID)
                        || !lookups.TryGetUnlockable(node.shipUnlockableID, node, out StoreUnlockableFacts facts))
                        continue;
                    name = facts.Name;
                    kind = ClassifyUnlockable(in facts);
                    price = node.itemCost;
                    owned = facts.Owned;
                    inStorage = facts.InStorage;
                    inStock = facts.InStock;
                    unlockableId = node.shipUnlockableID;
                }
                else if (node.buyItemIndex >= 0)
                {
                    if (!items.Add(node.buyItemIndex) || !lookups.TryGetItem(node.buyItemIndex, out StoreItemFacts facts))
                        continue;
                    name = facts.Name;
                    kind = StoreEntryKind.Item;
                    price = facts.Price;
                    itemIndex = node.buyItemIndex;
                }
                else if (node.buyVehicleIndex >= 0)
                {
                    if (!vehicles.Add(node.buyVehicleIndex)
                        || !lookups.TryGetVehicle(node.buyVehicleIndex, node, out StoreVehicleFacts facts))
                        continue;
                    name = facts.Name;
                    kind = StoreEntryKind.Vehicle;
                    price = facts.Price;
                    vehicleIndex = node.buyVehicleIndex;
                }
                else
                {
                    continue;
                }

                // A negative price is not a sale: the ship's starting furniture carries -1 and vanilla never sells it.
                if (price < 0)
                    continue;

                if (string.IsNullOrWhiteSpace(name))
                    name = noun;
                StoreClassificationOverride classification = (overrides ?? StoreClassificationOverrides.Empty).Lookup(name, noun);
                if (classification == StoreClassificationOverride.Hide)
                    continue;
                if (classification == StoreClassificationOverride.Upgrade)
                    kind = StoreEntryKind.Upgrade;
                else if (classification == StoreClassificationOverride.Furniture)
                    kind = StoreEntryKind.Furniture;

                into.Add(new StoreEntry
                {
                    Name = name,
                    Noun = noun,
                    SubmitText = BuyVerb + " " + noun,
                    Kind = kind,
                    Price = price,
                    Owned = owned,
                    InStorage = inStorage,
                    InStock = inStock,
                    ShipUnlockableId = unlockableId,
                    BuyItemIndex = itemIndex,
                    BuyVehicleIndex = vehicleIndex,
                    Node = node,
                });
            }
        }
    }
}

namespace LethalLib.Modules
{
    public static class Unlockables
    {
        public static List<RegisteredUnlockable> registeredUnlockables;
    }

    public class RegisteredUnlockable
    {
        public object unlockable;
        public StoreType StoreType;
    }

    public enum StoreType
    {
        None,
        ShipUpgrade,
        Decor,
    }

    public static class UnlockablesWithoutFields
    {
    }

    public static class UnlockablesWithEmptyUnreadableList
    {
        public static List<StubWithoutStoreType> registeredUnlockables = new List<StubWithoutStoreType>();
    }

    public class StubWithoutStoreType
    {
        public object unlockable;
    }
}
