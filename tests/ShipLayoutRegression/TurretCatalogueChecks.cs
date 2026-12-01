using System;
using Y4NGZCompany.ShipSystems.Layout;
using static Checks;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    // #1560 S7: the shipped TURRET catalogue entry and its save compatibility (row R23).
    internal static class TurretCatalogueChecks
    {
        internal static void Run()
        {
            try
            {
                CheckTurretCatalogueAndSave();
                Console.WriteLine("PASS [1560-S7-R23] TurretCatalogueEntryAndSaveRoundTrip");
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine("FAIL [1560-S7-R23] TurretCatalogueEntryAndSaveRoundTrip: " + ex.Message);
                throw new InvalidOperationException("Turret catalogue regression check failed.");
            }
        }

        private static void CheckTurretCatalogueAndSave()
        {
            Assert((int)ShipUpgradeId.Turret == 10,
                "Turret = 10 is a persisted/wire value and must not move.");
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.Turret, out ShipUpgradeDefinition definition),
                "the shipped catalogue must contain TURRET.");
            Assert(definition.Title == "TURRET", "the TURRET refit must keep its terminal title.");
            Assert(definition.ConfigName == "Turret",
                "TURRET must keep the Turret config key stem (Turret Enabled / Turret Price).");
            Assert(definition.MaxLevel == 1 && !definition.SelectableLevels,
                "TURRET must be a single-level refit (MaxLevel " + definition.MaxLevel + ").");
            Assert(definition.DefaultPrice == 900,
                "TURRET must default to 900 credits (DefaultPrice " + definition.DefaultPrice + ").");
            Assert(RefitPricing.PriceFor(definition, definition.DefaultPrice, 0, 1) == 900,
                "level 1 must cost 900 credits at the default price.");

            var owned = new RefitLedger();
            Assert(owned.SetLevel(ShipUpgradeId.Turret, 1)
                   && owned.SetLevel(ShipUpgradeId.WiderShip, 1)
                   && owned.SetLevel(ShipUpgradeId.FuelEfficiency, 3)
                   && owned.SetLevel(ShipUpgradeId.Beacon, 2),
                "the ledger must accept Turret level 1 alongside the existing refits.");
            string encoded = RefitSaveCodec.Encode(owned);
            Assert(encoded == "v2;1:1;7:3;9:2;10:1",
                "the v2 save must retain Turret as 10:1 and the other owned levels, got '" + encoded + "'.");

            var loaded = new RefitLedger();
            loaded.ReplaceWith(RefitSaveCodec.Decode(encoded));
            Assert(loaded.Count == 4 && loaded.LevelOf(ShipUpgradeId.Turret) == 1
                   && loaded.LevelOf(ShipUpgradeId.Beacon) == 2
                   && loaded.LevelOf(ShipUpgradeId.WiderShip) == 1
                   && loaded.LevelOf(ShipUpgradeId.FuelEfficiency) == 3,
                "decode and ledger replacement must preserve Turret level 1 and the other refits.");

            var withoutTurret = new RefitLedger();
            withoutTurret.ReplaceWith(RefitSaveCodec.Decode("v2;1:1;7:3;9:2"));
            Assert(withoutTurret.Count == 3 && withoutTurret.LevelOf(ShipUpgradeId.Turret) == 0,
                "a pre-Turret v2 save must still load without granting Turret.");
        }
    }
}
