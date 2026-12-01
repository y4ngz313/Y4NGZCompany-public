using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Collections;
using System.Linq;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1904 S7: ShipSystems with Davesco's ClickableTerminal. The custom terminal turns itself off
    /// while it is installed, and the ship upgrades are listed and bought in its store: rows built
    /// from the upgrades page's own rows and level prices, each buyable row buying its level through
    /// a direct purchase node that runs the same host purchase as a typed CONFIRM. The reflection
    /// bridge into ClickableTerminal itself needs the game and is not run here.
    /// </summary>
    internal static class ClickableTerminalChecks
    {
        private const string HostVerdict = "WIDER SHIP installed for $500. Credits remaining: $1500.";
        private const string TurretOrbit = "TURRET can only be purchased while the ship is in orbit.";

        internal static void Run()
        {
            EffectiveCustomTerminalTruthTable();
            OffNoticeNamesTheSavedValue();
            ShipUpgradesSectionPlacement();
            SequentialRowBuysTheNextLevel();
            OneLevelOwnedReadsOwned();
            MultiLevelPartlyOwnedShowsLevelAndNextPrice();
            MaxLevelReadsOwned();
            PaintJobsOneRowPerScheme();
            LockedRowReadsLockedWithReason();
            OnlyOfferedUpgradesGetRows();
            BuyableRowLevelIsPurchased();
            DirectNodeBuysOnceAndShowsHostVerdict();
            ClientDirectPurchaseShowsRequestWithHudLine();
            DirectPurchaseDisarmsTypedRequest();
            RefusalTextPassesThrough();
            DirectNodeIdentityIsByReference();
            TypedAnswerOnlyForTypedConfirmOrDeny();
            TypedFlowCreatesNoDirectNode();
            ClickableTerminalDetailHasNoFlavour();
            Console.WriteLine("ClickableTerminal regression checks passed (19 rows).");
        }

        // ---- the custom terminal switch ----

        private static void EffectiveCustomTerminalTruthTable()
        {
            const string row = "[S7-R1 EffectiveCustomTerminalTruthTable] with ClickableTerminal installed the custom terminal is off whatever Enable Custom Terminal says; without it the saved value passes through unchanged";
            foreach (bool configured in new[] { true, false })
            {
                Assert(ClickableTerminalRules.EffectiveCustomTerminal(configured, clickableTerminalInstalled: false) == configured,
                    row + ": without ClickableTerminal, Enable Custom Terminal = " + configured + " did not pass through.");
                Assert(!ClickableTerminalRules.EffectiveCustomTerminal(configured, clickableTerminalInstalled: true),
                    row + ": with ClickableTerminal, Enable Custom Terminal = " + configured + " left the custom terminal on.");
            }
        }

        private static void OffNoticeNamesTheSavedValue()
        {
            const string row = "[S7-R2 OffNoticeNamesTheSavedValue] the one log line says the enhanced terminal is off for the session, names the saved Enable Custom Terminal value as kept, and points to ClickableTerminal's SHIP UPGRADES store page";
            const string on = "ClickableTerminal is installed, so the enhanced terminal is off for this session (Enable Custom Terminal = true is kept unchanged). ShipSystems upgrades are listed in ClickableTerminal's SHIP UPGRADES store page.";
            string off = on.Replace("= true", "= false");
            Assert(ClickableTerminalRules.OffNotice(true) == on, row + ": saved true\n" + ClickableTerminalRules.OffNotice(true));
            Assert(ClickableTerminalRules.OffNotice(false) == off, row + ": saved false\n" + ClickableTerminalRules.OffNotice(false));
        }

        private static void ShipUpgradesSectionPlacement()
        {
            const string row = "[S7-R3 ShipUpgradesSectionPlacement] the rows join ClickableTerminal's SHIP UPGRADES section; with none, a new one goes before the first DECORATIONS or SUITS section, else at the end";
            Assert(ClickableTerminalRules.FindShipUpgradesSection(new[] { "ITEMS", "VEHICLES", "SHIP UPGRADES", "DECORATIONS" }, out _) == 2,
                row + ": the existing SHIP UPGRADES section was not found.");
            ExpectInsert(new[] { "ITEMS", "VEHICLES", "DECORATIONS", "SUITS" }, 2, row);
            ExpectInsert(new[] { "ITEMS", "SUITS" }, 1, row);
            ExpectInsert(new[] { "ITEMS", "VEHICLES" }, 2, row);
            ExpectInsert(Array.Empty<string>(), 0, row);
        }

        private static void ExpectInsert(string[] titles, int expected, string row)
        {
            int at = ClickableTerminalRules.FindShipUpgradesSection(titles, out int insertAt);
            Assert(at == -1 && insertAt == expected,
                row + ": [" + string.Join(", ", titles) + "] found " + at + ", inserts at " + insertAt + ", not " + expected + ".");
        }

        // ---- the store rows ----

        private static void SequentialRowBuysTheNextLevel()
        {
            const string row = "[S7-R4 SequentialRowBuysTheNextLevel] an unowned sequential upgrade lists its title, owned/max, and buys level owned+1 at the host's price of that level, dim only when the credits fall short";
            var host = new FakeHost();
            host.Rows.Add(Upgrade(ShipUpgradeId.FuelEfficiency, 0, 400));
            host.Prices[(ShipUpgradeId.FuelEfficiency, 1)] = 410;
            host.Prices[(ShipUpgradeId.FuelEfficiency, 2)] = 640;

            ClickableTerminalUpgradeRows.Row entry = Single(Build(host, 410), ShipUpgradeId.FuelEfficiency, row);
            Assert(entry.Label == "FUEL EFFICIENCY" && entry.OwnedCell == "0/3" && entry.OwnedLevel == 0,
                row + ": label '" + entry.Label + "', owned '" + entry.OwnedCell + "'.");
            Assert(entry.Buyable && entry.Level == 1 && entry.Price == 410 && entry.PriceCell == "$410",
                row + ": buys level " + entry.Level + " at '" + entry.PriceCell + "' (buyable " + entry.Buyable + ").");
            Assert(entry.Command == "buy fuel efficiency", row + ": command '" + entry.Command + "'.");
            Assert(!entry.Dim, row + ": dim with exactly enough credits.");
            Assert(Single(Build(host, 409), ShipUpgradeId.FuelEfficiency, row).Dim, row + ": not dim one credit short.");
        }

        private static void OneLevelOwnedReadsOwned()
        {
            const string row = "[S7-R5 OneLevelOwnedReadsOwned] an owned one-level upgrade reads Owned, with no owned column, and cannot be bought, whether or not the host still answers Success";
            foreach (ShipUpgradePurchaseResult availability in new[] { ShipUpgradePurchaseResult.NotAvailable, ShipUpgradePurchaseResult.Success })
            {
                var host = new FakeHost();
                host.Rows.Add(Upgrade(ShipUpgradeId.WiderShip, 1, 500, availability, "WIDER SHIP is already installed or at maximum level."));
                host.Prices[(ShipUpgradeId.WiderShip, 1)] = 500;
                host.Prices[(ShipUpgradeId.WiderShip, 2)] = 500;

                ClickableTerminalUpgradeRows.Row entry = Single(Build(host, 5000), ShipUpgradeId.WiderShip, row);
                string subject = row + " (" + availability + ")";
                Assert(entry.PriceCell == ClickableTerminalUpgradeRows.OwnedText && entry.OwnedCell.Length == 0,
                    subject + ": reads '" + entry.PriceCell + "' / '" + entry.OwnedCell + "'.");
                Assert(!entry.Buyable && entry.Level == 0 && entry.Dim, subject + ": an owned upgrade can be bought.");
            }
        }

        private static void MultiLevelPartlyOwnedShowsLevelAndNextPrice()
        {
            const string row = "[S7-R6 MultiLevelPartlyOwnedShowsLevelAndNextPrice] a three-level upgrade at level 1 reads 1/3 (in the owned column and under its label) and buys level 2 at level 2's price";
            var host = new FakeHost();
            host.Rows.Add(Upgrade(ShipUpgradeId.DoorCapacitor, 1, 480));
            host.Prices[(ShipUpgradeId.DoorCapacitor, 1)] = 300;
            host.Prices[(ShipUpgradeId.DoorCapacitor, 2)] = 480;
            host.Prices[(ShipUpgradeId.DoorCapacitor, 3)] = 720;

            ClickableTerminalUpgradeRows.Row entry = Single(Build(host, 1000), ShipUpgradeId.DoorCapacitor, row);
            Assert(entry.OwnedCell == "1/3" && entry.OwnedLevel == 1, row + ": owned '" + entry.OwnedCell + "'.");
            Assert(entry.Buyable && entry.Level == 2 && entry.PriceCell == "$480" && entry.Price == 480,
                row + ": buys level " + entry.Level + " at '" + entry.PriceCell + "'.");
            Assert(entry.Sub.StartsWith("Level 1/3. ", StringComparison.Ordinal), row + ": sub '" + entry.Sub + "'.");
        }

        private static void MaxLevelReadsOwned()
        {
            const string row = "[S7-R7 MaxLevelReadsOwned] a multi-level upgrade at its maximum reads Owned and 3/3, not Locked, and cannot be bought";
            var host = new FakeHost();
            host.Rows.Add(Upgrade(ShipUpgradeId.FuelEfficiency, 3, 960, ShipUpgradePurchaseResult.NotAvailable,
                "FUEL EFFICIENCY is already installed or at maximum level."));
            host.Prices[(ShipUpgradeId.FuelEfficiency, 4)] = 960;

            ClickableTerminalUpgradeRows.Row entry = Single(Build(host, 5000), ShipUpgradeId.FuelEfficiency, row);
            Assert(entry.PriceCell == ClickableTerminalUpgradeRows.OwnedText && entry.OwnedCell == "3/3",
                row + ": reads '" + entry.PriceCell + "' / '" + entry.OwnedCell + "'.");
            Assert(!entry.Buyable && entry.Level == 0, row + ": a maxed upgrade can be bought.");
        }

        private static void PaintJobsOneRowPerScheme()
        {
            const string row = "[S7-R8 PaintJobsOneRowPerScheme] PAINT JOBS lists one 'PAINT JOBS - <scheme>' row per scheme: unowned, each buys its scheme at the host's price of that level (a level the host does not price has no row); with a scheme owned, it reads Owned and every other scheme buys at the host's price, 0";
            ShipUpgradeCatalog.TryGet(ShipUpgradeId.PaintJobs, out ShipUpgradeDefinition paint);

            var fresh = new FakeHost();
            fresh.Rows.Add(Upgrade(ShipUpgradeId.PaintJobs, 0, 250));
            for (int level = 1; level <= paint.MaxLevel; level++)
            {
                if (level != 6)
                    fresh.Prices[(ShipUpgradeId.PaintJobs, level)] = 250;
            }
            List<ClickableTerminalUpgradeRows.Row> unowned = Build(fresh, 1000);
            Assert(unowned.Count == paint.MaxLevel - 1, row + ": " + unowned.Count + " rows for an unowned PAINT JOBS with one level unpriced.");
            for (int level = 1; level <= paint.MaxLevel; level++)
            {
                string label = "PAINT JOBS - " + paint.LevelName(level);
                ClickableTerminalUpgradeRows.Row entry = unowned.FirstOrDefault(candidate => candidate.Label == label);
                if (level == 6)
                {
                    Assert(entry == null, row + ": the unpriced scheme '" + label + "' has a row.");
                    continue;
                }
                Assert(entry != null && entry.Buyable && entry.Level == level && entry.PriceCell == "$250" && entry.Price == 250
                       && entry.Command == "buy paint jobs " + level,
                    row + ": unowned '" + label + "' does not buy scheme " + level + " at $250.");
            }

            var owned = new FakeHost();
            owned.Rows.Add(Upgrade(ShipUpgradeId.PaintJobs, 3, 0));
            for (int level = 1; level <= paint.MaxLevel; level++)
                owned.Prices[(ShipUpgradeId.PaintJobs, level)] = 0;
            List<ClickableTerminalUpgradeRows.Row> schemes = Build(owned, 0);
            Assert(schemes.Count == paint.MaxLevel, row + ": " + schemes.Count + " rows with a scheme owned.");
            for (int level = 1; level <= paint.MaxLevel; level++)
            {
                ClickableTerminalUpgradeRows.Row entry = schemes[level - 1];
                Assert(entry.Label == "PAINT JOBS - " + paint.LevelName(level), row + ": row " + level + " is '" + entry.Label + "'.");
                if (level == 3)
                    Assert(entry.PriceCell == ClickableTerminalUpgradeRows.OwnedText && !entry.Buyable,
                        row + ": the owned scheme reads '" + entry.PriceCell + "' (buyable " + entry.Buyable + ").");
                else
                    Assert(entry.Buyable && entry.Level == level && entry.PriceCell == "$0" && !entry.Dim,
                        row + ": scheme " + level + " reads '" + entry.PriceCell + "' at level " + entry.Level + ".");
            }
        }

        private static void ClickableTerminalDetailHasNoFlavour()
        {
            const string row = "[1904-S8-U1 ClickableTerminalDetailHasNoFlavour] the detail text of a store row is the upgrade's short description alone, for a single row and for every scheme row of PAINT JOBS, never joined with the flavour line";
            ShipUpgradeCatalog.TryGet(ShipUpgradeId.FuelEfficiency, out ShipUpgradeDefinition fuel);
            ShipUpgradeCatalog.TryGet(ShipUpgradeId.PaintJobs, out ShipUpgradeDefinition paint);
            Assert(fuel != null && paint != null
                && fuel.ShortDescription.Length > 0 && fuel.Flavor.Length > 0 && paint.ShortDescription.Length > 0 && paint.Flavor.Length > 0,
                row + ": the shipped catalogue must give FUEL EFFICIENCY and PAINT JOBS both a description and a flavour line.");

            Dictionary<ShipUpgradeId, ShipUpgradeRow> adapterRows = AdapterBuiltRows();
            Assert(adapterRows.ContainsKey(ShipUpgradeId.FuelEfficiency) && adapterRows.ContainsKey(ShipUpgradeId.PaintJobs),
                row + ": the shipped adapter listed no FUEL EFFICIENCY or PAINT JOBS row.");

            var host = new FakeHost();
            host.Rows.Add(adapterRows[ShipUpgradeId.FuelEfficiency]);
            host.Prices[(ShipUpgradeId.FuelEfficiency, 1)] = 410;
            ClickableTerminalUpgradeRows.Row entry = Single(Build(host, 1000), ShipUpgradeId.FuelEfficiency, row);
            Assert(entry.Text == fuel.ShortDescription && !entry.Text.Contains(fuel.Flavor, StringComparison.Ordinal),
                row + ": FUEL EFFICIENCY's text is [" + entry.Text + "].");

            var schemes = new FakeHost();
            schemes.Rows.Add(adapterRows[ShipUpgradeId.PaintJobs]);
            for (int level = 1; level <= paint.MaxLevel; level++)
                schemes.Prices[(ShipUpgradeId.PaintJobs, level)] = 250;
            List<ClickableTerminalUpgradeRows.Row> paintRows = Build(schemes, 1000);
            Assert(paintRows.Count == paint.MaxLevel, row + ": " + paintRows.Count + " PAINT JOBS rows.");
            foreach (ClickableTerminalUpgradeRows.Row scheme in paintRows)
                Assert(scheme.Text == paint.ShortDescription && !scheme.Text.Contains(paint.Flavor, StringComparison.Ordinal),
                    row + ": '" + scheme.Label + "' text is [" + scheme.Text + "].");
        }

        /// <summary>
        /// The shipped adapter's listing of the shipped catalogue (every refit offered at level 0, $400,
        /// available), copied field by field from the production assembly's row type into this
        /// project's compiled copy, so a field the production row gains reaches the code under test.
        /// </summary>
        private static Dictionary<ShipUpgradeId, ShipUpgradeRow> AdapterBuiltRows()
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            LedgerFrameRows.LoadProduction();
            Assembly production = typeof(LedgerFrameRows).GetField("_assembly", members).GetValue(null) as Assembly;
            Type adapter = production.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.ShipUpgradeAdapter", true);
            Type catalog = production.GetType("Y4NGZCompany.ShipSystems.Layout.ShipUpgradeCatalog", true);
            Type presence = production.GetType("Y4NGZCompany.ShipSystems.Layout.RefitModPresence", true);
            Type result = production.GetType("Y4NGZCompany.ShipSystems.Layout.ShipUpgradePurchaseResult", true);
            Type rowType = production.GetType("Y4NGZCompany.ShipSystems.ShipTerminal.ShipUpgradeRow", true);

            MethodInfo append = adapter.GetMethod("AppendRefits", members).MakeGenericMethod(typeof(object));
            ParameterInfo[] readers = append.GetParameters();
            Delegate Constant(ParameterInfo reader, object value)
            {
                MethodInfo invoke = reader.ParameterType.GetMethod("Invoke");
                ParameterExpression[] parameters = invoke.GetParameters().Select(p => Expression.Parameter(p.ParameterType)).ToArray();
                return Expression.Lambda(reader.ParameterType, Expression.Convert(Expression.Constant(value), invoke.ReturnType), parameters).Compile();
            }

            IList produced = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(rowType));
            using (IDisposable present = (IDisposable)presence.GetMethod("OverrideForTests", members).Invoke(null, new object[] { (Func<string, bool>)(guid => true) }))
            {
                append.Invoke(null, new object[]
                {
                    produced, catalog.GetProperty("All", members).GetValue(null), null,
                    Constant(readers[3], 0),
                    Constant(readers[4], 400),
                    Constant(readers[5], Enum.Parse(result, "Success")),
                });
            }

            var rows = new Dictionary<ShipUpgradeId, ShipUpgradeRow>();
            foreach (object source in produced)
            {
                var copy = new ShipUpgradeRow();
                foreach (FieldInfo from in rowType.GetFields(members).Where(f => !f.IsStatic))
                {
                    FieldInfo to = typeof(ShipUpgradeRow).GetField(from.Name, members);
                    if (to == null)
                        continue;
                    object value = from.GetValue(source);
                    to.SetValue(copy, to.FieldType.IsEnum ? Enum.ToObject(to.FieldType, Convert.ToInt32(value)) : value);
                }
                rows[copy.Id] = copy;
            }
            return rows;
        }

        private static void LockedRowReadsLockedWithReason()
        {
            const string row = "[S7-R9 LockedRowReadsLockedWithReason] an upgrade the host refuses reads Locked with the upgrades page's reason under it, cannot be bought and is dim whatever the credits; a refused PAINT JOBS keeps its owned scheme Owned and locks the rest";
            var host = new FakeHost();
            host.Rows.Add(Upgrade(ShipUpgradeId.Turret, 0, 900, ShipUpgradePurchaseResult.NotInOrbit, TurretOrbit));
            host.Rows.Add(Upgrade(ShipUpgradeId.BatteryShield, 0, 400, ShipUpgradePurchaseResult.NotAvailable,
                "BATTERY SHIELD is already installed or at maximum level."));
            host.Rows.Add(Upgrade(ShipUpgradeId.PaintJobs, 2, 0, ShipUpgradePurchaseResult.NotInOrbit,
                "PAINT JOBS can only be purchased while the ship is in orbit."));
            host.Prices[(ShipUpgradeId.Turret, 1)] = 900;
            host.Prices[(ShipUpgradeId.BatteryShield, 1)] = 400;
            for (int level = 1; level <= 8; level++)
                host.Prices[(ShipUpgradeId.PaintJobs, level)] = 0;
            List<ClickableTerminalUpgradeRows.Row> rows = Build(host, 100000);

            ClickableTerminalUpgradeRows.Row turret = Single(rows, ShipUpgradeId.Turret, row);
            Assert(turret.PriceCell == ClickableTerminalUpgradeRows.LockedText && turret.Sub == TurretOrbit,
                row + ": TURRET reads '" + turret.PriceCell + "' with '" + turret.Sub + "'.");
            Assert(!turret.Buyable && turret.Level == 0 && turret.Dim, row + ": a locked TURRET can be bought or is not dim.");

            ClickableTerminalUpgradeRows.Row shield = Single(rows, ShipUpgradeId.BatteryShield, row);
            Assert(shield.PriceCell == ClickableTerminalUpgradeRows.LockedText && shield.Sub == "Not available yet." && !shield.Buyable,
                row + ": a NotAvailable BATTERY SHIELD below its maximum reads '" + shield.PriceCell + "' with '" + shield.Sub + "'.");

            List<ClickableTerminalUpgradeRows.Row> paint = rows.Where(entry => entry.Id == ShipUpgradeId.PaintJobs).ToList();
            Assert(paint.Count == 8 && paint.All(entry => !entry.Buyable), row + ": a refused PAINT JOBS has a buyable scheme.");
            Assert(paint[1].PriceCell == ClickableTerminalUpgradeRows.OwnedText, row + ": the owned scheme reads '" + paint[1].PriceCell + "'.");
            Assert(paint.Where((entry, index) => index != 1).All(entry => entry.PriceCell == ClickableTerminalUpgradeRows.LockedText
                    && entry.Sub == "PAINT JOBS can only be purchased while the ship is in orbit."),
                row + ": an unowned scheme of a refused PAINT JOBS is not Locked with its reason.");
        }

        private static void OnlyOfferedUpgradesGetRows()
        {
            const string row = "[S7-R10 OnlyOfferedUpgradesGetRows] only upgrades the upgrades page lists get a row: none for an upgrade the host does not offer, none for one whose mod is missing";
            var host = new FakeHost();
            host.Rows.Add(Upgrade(ShipUpgradeId.WiderShip, 0, 500));
            host.Rows.Add(Upgrade(ShipUpgradeId.BatteryShield, 0, 400));
            host.Rows.Add(Upgrade(ShipUpgradeId.ShipCameras, 0, 300));
            host.Missing.Add(ShipUpgradeId.ShipCameras);
            foreach (ShipUpgradeDefinition definition in ShipUpgradeCatalog.All)
            {
                for (int level = 1; level <= definition.MaxLevel; level++)
                    host.Prices[(definition.Id, level)] = definition.DefaultPrice;
            }

            ShipUpgradeId[] listed = Build(host, 5000).Select(entry => entry.Id).Distinct().OrderBy(id => id).ToArray();
            Assert(listed.SequenceEqual(new[] { ShipUpgradeId.WiderShip, ShipUpgradeId.BatteryShield }.OrderBy(id => id)),
                row + ": rows for " + string.Join(", ", listed) + ".");
        }

        private static void BuyableRowLevelIsPurchased()
        {
            const string row = "[S7-R11 BuyableRowLevelIsPurchased] the level a buyable row names is the level its direct node buys";
            FakeHost host = OfferingEverything();
            host.Rows.RemoveAll(entry => entry.Id == ShipUpgradeId.FuelEfficiency);
            host.Rows.Add(Upgrade(ShipUpgradeId.FuelEfficiency, 1, 640));
            Terminal terminal = Registered(host);

            ClickableTerminalUpgradeRows.Row entry = Single(Build(host, 5000), ShipUpgradeId.FuelEfficiency, row);
            Assert(entry.Buyable && entry.Level == 2, row + ": FUEL EFFICIENCY at level 1 offers level " + entry.Level + ".");
            Load(terminal, host, VanillaUpgradesCommand.DirectPurchaseNode(terminal, entry.Id, entry.Level));
            Assert(host.Purchases.Count == 1 && host.Purchases[0].Id == ShipUpgradeId.FuelEfficiency && host.Purchases[0].Level == 2,
                row + ": the row's direct node bought " + string.Join(", ", host.Purchases.Select(p => p.Id + " " + p.Level)) + ".");
        }

        // ---- the direct purchase node ----

        private static void DirectNodeBuysOnceAndShowsHostVerdict()
        {
            const string row = "[S7-R12 DirectNodeBuysOnceAndShowsHostVerdict] a direct node (named ShipSystemsUpgrades.Direct.<id>.<level>, every vanilla buy field -1, cost 0, one per terminal and level, replaced once destroyed) buys its level once per load through the host seam and shows the host's verdict on the live result node, without the client's HUD line";
            FakeHost host = OfferingEverything();
            host.PurchaseText = HostVerdict;
            Terminal terminal = Registered(host);
            terminal.groupCredits = 2000;

            TerminalNode direct = VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.WiderShip, 1);
            Assert(direct != null && direct.name == "ShipSystemsUpgrades.Direct.WiderShip.1",
                row + ": the direct node is named '" + (direct != null ? direct.name : null) + "'.");
            Assert(direct.buyItemIndex == -1 && direct.buyVehicleIndex == -1 && direct.shipUnlockableID == -1
                   && direct.buyRerouteToMoon == -1 && direct.itemCost == 0 && !direct.isConfirmationNode,
                row + ": the direct node carries a vanilla buy field or a cost.");
            Assert(ReferenceEquals(VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.WiderShip, 1), direct),
                row + ": a second request made a second node for the same level.");
            Assert(!ReferenceEquals(VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.WiderShip, 2), direct)
                   && !ReferenceEquals(VanillaUpgradesCommand.DirectPurchaseNode(Registered(host), ShipUpgradeId.WiderShip, 1), direct),
                row + ": another level or another terminal shares the node.");

            TerminalNode shown = Load(terminal, host, direct);
            Assert(host.Purchases.Count == 1 && host.Purchases[0].Id == ShipUpgradeId.WiderShip && host.Purchases[0].Level == 1
                   && ReferenceEquals(host.Purchases[0].Terminal, terminal),
                row + ": loading the direct node made " + host.Purchases.Count + " purchase calls, not one for WIDER SHIP level 1.");
            Assert(!ReferenceEquals(shown, direct) && VanillaUpgradesCommand.IsOwnNode(shown) && shown.name == VanillaUpgradesCommand.ResultName,
                row + ": the direct node did not swap to the result node.");
            Assert(shown.displayText == HostVerdict + "\n\n", row + ": the verdict\n" + shown.displayText);
            Assert(terminal.groupCredits == 2000, row + ": credits changed to " + terminal.groupCredits + ".");

            Load(terminal, host, direct);
            Assert(host.Purchases.Count == 2, row + ": a second load made " + (host.Purchases.Count - 1) + " purchase calls, not one.");

            UnityEngine.Object.Destroy(direct);
            TerminalNode fresh = VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.WiderShip, 1);
            Assert(fresh != null && !ReferenceEquals(fresh, direct) && fresh.name == "ShipSystemsUpgrades.Direct.WiderShip.1",
                row + ": a destroyed direct node was handed on.");
            Load(terminal, host, fresh);
            Assert(host.Purchases.Count == 3 && host.Purchases[2].Level == 1, row + ": the fresh node did not buy WIDER SHIP level 1.");
        }

        private static void ClientDirectPurchaseShowsRequestWithHudLine()
        {
            const string row = "[S7-R13 ClientDirectPurchaseShowsRequestWithHudLine] on a client the direct node sends one request and shows the request text with the HUD line, credits untouched";
            FakeHost host = OfferingEverything();
            host.Server = false;
            host.PurchaseText = "Purchase request sent for WIDER SHIP.";
            Terminal terminal = Registered(host);
            terminal.groupCredits = 900;

            TerminalNode shown = Load(terminal, host, VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.WiderShip, 1));
            Assert(host.Purchases.Count == 1 && host.Purchases[0].Id == ShipUpgradeId.WiderShip && host.Purchases[0].Level == 1,
                row + ": " + host.Purchases.Count + " purchase calls.");
            Assert(shown.displayText == "Purchase request sent for WIDER SHIP.\nThe result appears on your HUD.\n\n",
                row + ": the client text\n" + shown.displayText);
            Assert(terminal.groupCredits == 900, row + ": the client changed credits to " + terminal.groupCredits + ".");
        }

        private static void DirectPurchaseDisarmsTypedRequest()
        {
            const string row = "[S7-R14 DirectPurchaseDisarmsTypedRequest] a store purchase disarms a typed request on screen: a later typed CONFIRM buys nothing and reads No upgrade selected";
            FakeHost host = OfferingEverything();
            Terminal terminal = Registered(host);

            TerminalNode request = Load(terminal, host, Parse(terminal, host, "buy wider ship"));
            Assert(request.overrideOptions, row + ": the typed request was not armed.");
            TerminalNode confirm = Option(request, "confirm");

            Load(terminal, host, VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.BatteryShield, 1));
            TerminalNode shown = Load(terminal, host, confirm);
            Assert(host.Purchases.Count == 1 && host.Purchases[0].Id == ShipUpgradeId.BatteryShield,
                row + ": purchases " + string.Join(", ", host.Purchases.Select(p => p.Id + " " + p.Level)) + ".");
            Assert(shown.displayText == "No upgrade selected.\n\n", row + ": the later CONFIRM\n" + shown.displayText);
        }

        private static void RefusalTextPassesThrough()
        {
            const string row = "[S7-R15 RefusalTextPassesThrough] the host's refusal for too few credits is shown as the host wrote it";
            const string refusal = "Insufficient credits for WIDER SHIP. Required: $500.";
            FakeHost host = OfferingEverything();
            host.PurchaseText = refusal;
            Terminal terminal = Registered(host);
            terminal.groupCredits = 100;

            TerminalNode shown = Load(terminal, host, VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.WiderShip, 1));
            Assert(shown.displayText == refusal + "\n\n", row + ": the refusal\n" + shown.displayText);
            Assert(terminal.groupCredits == 100, row + ": credits changed to " + terminal.groupCredits + ".");
        }

        private static void DirectNodeIdentityIsByReference()
        {
            const string row = "[S7-R16 DirectNodeIdentityIsByReference] only a node DirectPurchaseNode made is a direct node (the one the affordability bypass loads): not our page, request, confirm or result node, not a vanilla node, not a node named like ours";
            FakeHost host = OfferingEverything();
            host.PurchaseText = HostVerdict;
            Vanilla vanilla = VanillaKeywords();
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);

            TerminalNode direct = VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.WiderShip, 1);
            Assert(VanillaUpgradesCommand.IsDirectPurchaseNode(direct), row + ": the direct node is not recognised.");

            TerminalNode request = Load(terminal, host, Parse(terminal, host, "buy wider ship"));
            TerminalNode confirm = Option(request, "confirm");
            TerminalNode result = Load(terminal, host, confirm);
            var spoof = new TerminalNode { name = direct.name };
            var others = new (string Name, TerminalNode Node)[]
            {
                ("page", vanilla.Upgrades.specialKeywordResult),
                ("request", request),
                ("confirm", confirm),
                ("deny", Option(request, "deny")),
                ("result", result),
                ("vanilla flashlight", vanilla.BuyFlashlight),
                ("same-named node", spoof),
                ("null", null),
            };
            foreach ((string name, TerminalNode node) in others)
                Assert(!VanillaUpgradesCommand.IsDirectPurchaseNode(node), row + ": the " + name + " node reads as a direct node.");
        }

        private static void TypedAnswerOnlyForTypedConfirmOrDeny()
        {
            const string row = "[S7-R17 TypedAnswerOnlyForTypedConfirmOrDeny] the window-closing text is the result of a typed CONFIRM or the deny text of a typed DENY on this terminal, and nothing for a store purchase's result or any other node";
            FakeHost host = OfferingEverything();
            host.PurchaseText = HostVerdict;
            Terminal terminal = Registered(host);
            Terminal other = Registered(host);

            TerminalNode request = Load(terminal, host, Parse(terminal, host, "buy wider ship"));
            TerminalNode result = Load(terminal, host, Option(request, "confirm"));
            Assert(VanillaUpgradesCommand.TypedAnswerText(terminal, result) == HostVerdict + "\n\n",
                row + ": a typed CONFIRM's result reads '" + VanillaUpgradesCommand.TypedAnswerText(terminal, result) + "'.");
            Assert(VanillaUpgradesCommand.TypedAnswerText(other, result) == null, row + ": another terminal's result is a typed answer here.");
            Assert(VanillaUpgradesCommand.TypedAnswerText(terminal, request) == null && VanillaUpgradesCommand.TypedAnswerText(terminal, null) == null,
                row + ": the request node or no node reads as a typed answer.");

            TerminalNode bought = Load(terminal, host, VanillaUpgradesCommand.DirectPurchaseNode(terminal, ShipUpgradeId.WiderShip, 1));
            Assert(ReferenceEquals(bought, result) && VanillaUpgradesCommand.TypedAnswerText(terminal, bought) == null,
                row + ": a store purchase's result reads as a typed answer.");

            request = Load(terminal, host, Parse(terminal, host, "buy wider ship"));
            TerminalNode denied = Load(terminal, host, Option(request, "deny"));
            Assert(VanillaUpgradesCommand.TypedAnswerText(terminal, denied) == "Cancelled order.\n\n",
                row + ": a typed DENY reads '" + VanillaUpgradesCommand.TypedAnswerText(terminal, denied) + "'.");
        }

        private static void TypedFlowCreatesNoDirectNode()
        {
            const string row = "[S7-R18 TypedFlowCreatesNoDirectNode] without ClickableTerminal no direct node exists: registration and a typed buy, CONFIRM and DENY never make or load one, and no keyword or option points at one";
            FakeHost host = OfferingEverything();
            host.PurchaseText = HostVerdict;
            Vanilla vanilla = VanillaKeywords();
            var terminal = new Terminal { terminalNodes = vanilla.List };
            VanillaUpgradesCommand.Register(terminal, host);

            var loaded = new List<TerminalNode>();
            TerminalNode request = Load(terminal, host, Parse(terminal, host, "buy fuel efficiency"));
            loaded.Add(request);
            loaded.Add(Load(terminal, host, Option(request, "confirm")));
            request = Load(terminal, host, Parse(terminal, host, "buy paint jobs 3"));
            loaded.Add(request);
            loaded.Add(Load(terminal, host, Option(request, "deny")));
            loaded.Add(Load(terminal, host, vanilla.Upgrades.specialKeywordResult));
            Assert(loaded.All(node => !VanillaUpgradesCommand.IsDirectPurchaseNode(node)), row + ": the typed flow loaded a direct node.");

            var reachable = new List<TerminalNode>();
            foreach (TerminalKeyword keyword in vanilla.List.allKeywords)
            {
                if (keyword == null)
                    continue;
                reachable.Add(keyword.specialKeywordResult);
                foreach (CompatibleNoun noun in keyword.compatibleNouns ?? Array.Empty<CompatibleNoun>())
                {
                    reachable.Add(noun.result);
                    foreach (CompatibleNoun option in noun.result?.terminalOptions ?? Array.Empty<CompatibleNoun>())
                        reachable.Add(option.result);
                }
            }
            Assert(reachable.All(node => !VanillaUpgradesCommand.IsDirectPurchaseNode(node)), row + ": a keyword or option points at a direct node.");
        }

        // ---- fixture ----

        private static List<ClickableTerminalUpgradeRows.Row> Build(FakeHost host, int credits)
        {
            var offered = new List<ShipUpgradeRow>();
            VanillaUpgradesCommand.ReadOfferedRows(host, offered);
            var rows = new List<ClickableTerminalUpgradeRows.Row>();
            ClickableTerminalUpgradeRows.Build(offered, host.TryGetLevelPrice, credits, rows);
            return rows;
        }

        private static ClickableTerminalUpgradeRows.Row Single(List<ClickableTerminalUpgradeRows.Row> rows, ShipUpgradeId id, string row)
        {
            List<ClickableTerminalUpgradeRows.Row> matches = rows.Where(entry => entry.Id == id).ToList();
            Assert(matches.Count == 1, row + ": " + matches.Count + " rows for " + id + ".");
            return matches[0];
        }

        private sealed class FakeHost : IVanillaUpgradesHost
        {
            internal bool Server = true;
            internal string PurchaseText = string.Empty;
            internal readonly HashSet<ShipUpgradeId> Missing = new();
            internal readonly List<ShipUpgradeRow> Rows = new();
            internal readonly Dictionary<(ShipUpgradeId, int), int> Prices = new();
            internal readonly List<(Terminal Terminal, ShipUpgradeId Id, int Level)> Purchases = new();

            // With ClickableTerminal installed the custom terminal is off.
            public bool CustomTerminalEnabled => false;
            public bool IsServer => Server;
            public bool HasHostState => true;
            public bool IsUpgradePresent(ShipUpgradeId id) => !Missing.Contains(id);
            public bool IsApplicationCommand(string command) => false;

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
            internal TerminalKeyword Upgrades;
            internal TerminalNode BuyFlashlight;
        }

        /// <summary>The vanilla words these rows meet: buy with an item noun, confirm, deny and upgrades.</summary>
        private static Vanilla VanillaKeywords()
        {
            var vanilla = new Vanilla();
            var buy = new TerminalKeyword { name = "Buy", word = "buy", isVerb = true };
            vanilla.BuyFlashlight = new TerminalNode { name = "buyFlashlight", buyItemIndex = 0, itemCost = 15 };
            var flashlight = new TerminalKeyword { name = "Flashlight", word = "flashlight", defaultVerb = buy };
            buy.compatibleNouns = new[] { new CompatibleNoun(flashlight, vanilla.BuyFlashlight) };
            vanilla.Upgrades = new TerminalKeyword
            {
                name = "Upgrades",
                word = "upgrades",
                specialKeywordResult = new TerminalNode { name = "ShipCosmeticsList", displayText = "To order any item, use the word BUY.\n" },
            };
            vanilla.List = new TerminalNodesList
            {
                allKeywords = new[]
                {
                    buy, flashlight, vanilla.Upgrades,
                    new TerminalKeyword { name = "Confirm", word = "confirm", isVerb = true },
                    new TerminalKeyword { name = "Deny", word = "deny", isVerb = true },
                },
            };
            return vanilla;
        }

        private static Terminal Registered(FakeHost host)
        {
            var terminal = new Terminal { terminalNodes = VanillaKeywords().List };
            VanillaUpgradesCommand.Register(terminal, host);
            return terminal;
        }

        /// <summary>Every shipped upgrade offered at level 0 for its default price, every level priced the same.</summary>
        private static FakeHost OfferingEverything()
        {
            var host = new FakeHost();
            foreach (ShipUpgradeDefinition definition in ShipUpgradeCatalog.All)
            {
                host.Rows.Add(Upgrade(definition.Id, 0, definition.DefaultPrice));
                for (int level = 1; level <= definition.MaxLevel; level++)
                    host.Prices[(definition.Id, level)] = definition.DefaultPrice;
            }
            return host;
        }

        private static ShipUpgradeRow Upgrade(ShipUpgradeId id, int level, int cost,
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

        /// <summary>Vanilla's typed sentence through the parse postfix (vanilla itself matched nothing).</summary>
        private static TerminalNode Parse(Terminal terminal, FakeHost host, string sentence)
        {
            terminal.screenText.text = "Welcome.\n\n" + sentence;
            terminal.textAdded = sentence.Length;
            TerminalNode result = Terminal.UnknownWordNode;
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

        private static TerminalNode Option(TerminalNode request, string word)
        {
            CompatibleNoun option = (request.terminalOptions ?? Array.Empty<CompatibleNoun>())
                .FirstOrDefault(candidate => candidate.noun != null && candidate.noun.word == word);
            Assert(option != null && option.result != null, "The request has no " + word + " option.");
            return option.result;
        }
    }
}
