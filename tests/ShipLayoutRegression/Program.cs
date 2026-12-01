using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Quota;
using Y4NGZCore.Modules.ShipSystems;
using static Checks;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    internal static class Program
    {
        private const string BepInDependencyTypeName = "BepInDependency";
        private const int HardDependency = 1;
        private const int SoftDependency = 2;

        private static int Main(string[] args)
        {
            string repositoryRoot = RepoRoot.Find();
            string shipSystemsDll = args.Length > 0
                ? args[0]
                : Path.Combine(repositoryRoot, "src", "Y4NGZShipSystems", "bin", "Debug", "Y4NGZShipSystems.dll");

            BeaconChecks.Run();
            RoofPostChecks.Run();
            TwoStoryRoomTriggerChecks.Run();
            TurretCatalogueChecks.Run();
            CheckPersistedUpgradeIdsKeepTheirValues();
            CheckRetiredId8SaveEntryIsDropped();
            CheckSurgeGuardCatalogueAndSaveRoundTrip();
            CheckReserveCellCatalogueAndSaveRoundTrip();
            CheckDoorCapacitorCatalogueAndSaveRoundTrip();
            CheckShipModBridgesAreSoftDependencies(shipSystemsDll);
            CheckLeveledRefitIsOfferedOneLevelAtATime();
            SelectablePricingChecks.Run();
            CheckV1SaveDecodesAsLevelOne();
            CheckWireRoundTripKeepsLevels();
            CheckLateJoinSnapshotReproducesLevels();
            WiderShipSideChecks.Run();
            CheckFiringResetsLevelsToZero();
            CheckRefitEffectSeesEveryLifecycleLevel();
            RefitEffectLifecycleChecks.Run();
            CheckClientWithoutSaveReceivesHostOwnedSetOnJoin();
            CheckHostSaveRoundTripsBothRefits();
            CheckClientPurchaseRefusedOutsideOrbitOrWithoutMod();
            CheckDisabledRefitIsRefusedAndNotOffered();
            CheckRequiredModGatesDynamicUpgrade();
            CheckFiredCrossGradeNeverBlocksTheLever();
            RefitDepartureChecks.Run(shipSystemsDll);
            ShipUpgradeGrantChecks.Run();
            StartingUpgradeChecks.Run();
            CheckTeardownLeavesNoRefitRegistrations();

            Console.WriteLine("Ship layout regression checks passed.");
            return 0;
        }

        // Save and wire IDs must stay stable, but the catalogue can grow beyond the layout refits.
        private static void CheckPersistedUpgradeIdsKeepTheirValues()
        {
            const string row = nameof(CheckPersistedUpgradeIdsKeepTheirValues);
            Assert((int)ShipUpgradeId.WiderShip == 1 && (int)ShipUpgradeId.TwoStoryShip == 2,
                row + ": WiderShip = 1 and TwoStoryShip = 2 are persisted/wire values and must not move.");

            var ids = new HashSet<ShipUpgradeId>();
            foreach (ShipUpgradeDefinition definition in ShipUpgradeCatalog.All)
            {
                Assert(ids.Add(definition.Id),
                    row + ": catalog IDs must be unique; duplicate id " + (int)definition.Id + ".");
                Assert(definition.MaxLevel >= 1,
                    row + ": every catalog entry must have at least one level; id " + (int)definition.Id + ".");
            }
        }

        // #1760: the pulse refit was cut. Id 8 stays reserved in the enum so an old save still
        // parses; the catalogue no longer defines it, so the ledger drops it on load and the next
        // encode omits it.
        private static void CheckRetiredId8SaveEntryIsDropped()
        {
            const string row = nameof(CheckRetiredId8SaveEntryIsDropped);
            Assert((int)ShipUpgradeId.EmpPulse == 8,
                row + ": retired id 8 must stay reserved in the enum so old saves keep parsing.");
            Assert(!ShipUpgradeCatalog.TryGet(ShipUpgradeId.EmpPulse, out _)
                   && !ShipUpgradeCatalog.All.Any(definition => (int)definition.Id == 8),
                row + ": no shipped catalogue definition may use retired id 8.");

            const string save = "v2;1:1;8:1;9:2";
            IReadOnlyList<RefitLevel> decoded = null;
            try
            {
                decoded = RefitSaveCodec.Decode(save);
            }
            catch (Exception ex)
            {
                Assert(false, row + ": decoding a save that owns retired id 8 must not throw, got " + ex.GetType().Name + ".");
            }

            Assert(decoded.Select(entry => (entry.Id, entry.Level)).SequenceEqual(
                    new[] { (ShipUpgradeId.WiderShip, 1), (ShipUpgradeId.Beacon, 2) }),
                row + ": decoding must keep exactly Wider Ship 1 and Beacon 2 and drop retired id 8.");

            var restored = new RefitLedger();
            restored.ReplaceWith(decoded);
            Assert(restored.LevelOf(ShipUpgradeId.EmpPulse) == 0 && restored.Count == 2,
                row + ": a restored ledger must not own retired id 8.");
            Assert(RefitSaveCodec.Encode(restored) == "v2;1:1;9:2",
                row + ": the next encode must omit retired id 8 and keep the other refits.");
            Assert(RefitSaveCodec.Decode("8").Count == 0,
                row + ": a legacy v1 save that owned only retired id 8 must decode to no entries.");
            Assert(!restored.SetLevel(ShipUpgradeId.EmpPulse, 1),
                row + ": the ledger must refuse to grant retired id 8.");
        }

        // #1760 S3: the new one-shot refit gets its own persisted ID, never retired ID 8.
        private static void CheckSurgeGuardCatalogueAndSaveRoundTrip()
        {
            const string row = "[1760-S3-L1]";
            Assert((int)ShipUpgradeId.SurgeGuard == 11
                   && ShipUpgradeCatalog.TryGet(ShipUpgradeId.SurgeGuard, out ShipUpgradeDefinition definition)
                   && definition.MaxLevel == 1 && definition.DefaultPrice == 500
                   && definition.ConfigName == "Surge Guard",
                row + ": Surge Guard must be id 11, one level, 500 credits, with config stem Surge Guard.");
            Assert(!ShipUpgradeCatalog.TryGet((ShipUpgradeId)8, out _),
                row + ": retired id 8 must remain absent from the catalogue.");

            var owned = new RefitLedger();
            Assert(owned.SetLevel(ShipUpgradeId.SurgeGuard, 1),
                row + ": Surge Guard level 1 must be grantable.");
            string encoded = RefitSaveCodec.Encode(owned);
            Assert(encoded == "v2;11:1",
                row + ": the save must encode Surge Guard as 11:1.");
            var restored = new RefitLedger();
            restored.ReplaceWith(RefitSaveCodec.Decode(encoded));
            Assert(restored.Count == 1 && restored.LevelOf(ShipUpgradeId.SurgeGuard) == 1,
                row + ": the 11:1 save must round-trip Surge Guard level 1.");
        }

        // #1760 W13-S2: Reserve Cell has its own persisted ID and coexists with Surge Guard.
        private static void CheckReserveCellCatalogueAndSaveRoundTrip()
        {
            const string row = "[1760-W13S2-C1]";
            Assert((int)ShipUpgradeId.ReserveCell == 12
                   && ShipUpgradeCatalog.TryGet(ShipUpgradeId.ReserveCell, out ShipUpgradeDefinition definition)
                   && definition.Title == "RESERVE CELL" && definition.MaxLevel == 1 && definition.DefaultPrice == 600
                   && definition.ConfigName == "Reserve Cell" && definition.DefaultEnabled,
                row + ": Reserve Cell must be id 12, titled RESERVE CELL, one level, 600 credits, enabled by default, with config stem Reserve Cell.");

            var owned = new RefitLedger();
            Assert(owned.SetLevel(ShipUpgradeId.ReserveCell, 1),
                row + ": Reserve Cell level 1 must be grantable.");
            string encoded = RefitSaveCodec.Encode(owned);
            Assert(encoded == "v2;12:1",
                row + ": the save must encode Reserve Cell alone as v2;12:1.");
            var restored = new RefitLedger();
            restored.ReplaceWith(RefitSaveCodec.Decode(encoded));
            Assert(restored.Count == 1 && restored.LevelOf(ShipUpgradeId.ReserveCell) == 1,
                row + ": the 12:1 save must round-trip only Reserve Cell level 1.");

            Assert(owned.SetLevel(ShipUpgradeId.SurgeGuard, 1),
                row + ": Surge Guard level 1 must coexist with Reserve Cell level 1.");
            encoded = RefitSaveCodec.Encode(owned);
            Assert(encoded == "v2;11:1;12:1",
                row + ": the combined save must encode Surge Guard and Reserve Cell as v2;11:1;12:1.");
            restored.ReplaceWith(RefitSaveCodec.Decode(encoded));
            Assert(restored.Count == 2 && restored.LevelOf(ShipUpgradeId.SurgeGuard) == 1
                   && restored.LevelOf(ShipUpgradeId.ReserveCell) == 1,
                row + ": the combined save must round-trip exactly Surge Guard level 1 and Reserve Cell level 1.");
            Assert(!owned.SetLevel(ShipUpgradeId.ReserveCell, 2) && owned.LevelOf(ShipUpgradeId.ReserveCell) == 1,
                row + ": the ledger must refuse Reserve Cell level 2 and preserve level 1.");
        }

        // #1760 W13-S4: Door Capacitor uses three sequential levels and its own persisted ID.
        private static void CheckDoorCapacitorCatalogueAndSaveRoundTrip()
        {
            const string row = "[1760-W13S4-C1]";
            Assert((int)ShipUpgradeId.DoorCapacitor == 13,
                row + ": Door Capacitor must keep persisted id 13.");
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.DoorCapacitor, out ShipUpgradeDefinition definition)
                   && definition.Title == "DOOR CAPACITOR" && definition.MaxLevel == 3 && definition.DefaultPrice == 300
                   && definition.ConfigName == "Door Capacitor" && definition.DefaultEnabled,
                row + ": Door Capacitor must be titled DOOR CAPACITOR, three levels, 300 credits, enabled by default, with config stem Door Capacitor.");
            Assert(RefitPricing.PriceFor(definition, definition.DefaultPrice, 0, 1) == 300,
                row + ": Door Capacitor level 1 must cost 300 credits.");
            Assert(RefitPricing.PriceFor(definition, definition.DefaultPrice, 1, 2) == 480,
                row + ": Door Capacitor level 2 must cost 480 credits.");
            Assert(RefitPricing.PriceFor(definition, definition.DefaultPrice, 2, 3) == 720,
                row + ": Door Capacitor level 3 must cost 720 credits.");

            var owned = new RefitLedger();
            Assert(owned.SetLevel(ShipUpgradeId.DoorCapacitor, 1),
                row + ": Door Capacitor level 1 must be grantable.");
            Assert(owned.SetLevel(ShipUpgradeId.DoorCapacitor, 2),
                row + ": Door Capacitor must advance from level 1 to level 2.");
            string encoded = RefitSaveCodec.Encode(owned);
            Assert(encoded == "v2;13:2",
                row + ": the save must encode Door Capacitor alone as v2;13:2.");
            var restored = new RefitLedger();
            restored.ReplaceWith(RefitSaveCodec.Decode(encoded));
            Assert(restored.Count == 1 && restored.LevelOf(ShipUpgradeId.DoorCapacitor) == 2,
                row + ": the 13:2 save must round-trip only Door Capacitor level 2.");
            Assert(!owned.SetLevel(ShipUpgradeId.DoorCapacitor, 4) && owned.LevelOf(ShipUpgradeId.DoorCapacitor) == 2,
                row + ": the ledger must refuse Door Capacitor level 4 and preserve level 2.");
        }

        // The refits borrow layout bundles from Wider Ship Mod and 2 Story Ship, and CustomPosters
        // snapshots installed ship mods. None of them may ever become a hard dependency: the
        // bridges degrade to "mod not installed". Read from the built plugin's metadata - the
        // assembly is never loaded, so no Unity or BepInEx reference is needed here.
        private static void CheckShipModBridgesAreSoftDependencies(string dllPath)
        {
            Assert(File.Exists(dllPath), "Build Y4NGZShipSystems (Debug) first; missing " + dllPath);

            using var stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            MetadataReader reader = pe.GetMetadataReader();
            Assert(reader.GetString(reader.GetAssemblyDefinition().Name) == "Y4NGZShipSystems",
                "The dependency check must inspect the Ship Systems assembly.");

            var soft = new List<string>();
            var hard = new List<string>();
            var provider = new AttributeTypeProvider();
            foreach (CustomAttributeHandle handle in reader.GetAssemblyDefinition().GetCustomAttributes()
                         .Concat(PluginTypeAttributes(reader)))
            {
                CustomAttribute attribute = reader.GetCustomAttribute(handle);
                if (AttributeTypeName(reader, attribute) != BepInDependencyTypeName)
                    continue;

                CustomAttributeValue<string> value = attribute.DecodeValue(provider);
                string guid = (string)value.FixedArguments[0].Value;
                int flags = value.FixedArguments.Length > 1 && value.FixedArguments[^1].Value is int f
                    ? f
                    : HardDependency;
                (flags == SoftDependency ? soft : hard).Add(guid);
            }

            foreach (string bridge in new[] { "mborsh.WiderShipMod", "MelanieMelicious.2StoryShip", "CustomPosters" })
            {
                Assert(soft.Contains(bridge, StringComparer.Ordinal),
                    bridge + " must be a SOFT BepInDependency of Y4NGZShipSystems (soft: "
                    + string.Join(", ", soft) + ").");
                Assert(!hard.Contains(bridge, StringComparer.Ordinal),
                    bridge + " must never be a hard BepInDependency of Y4NGZShipSystems.");
            }
        }

        private static void CheckLeveledRefitIsOfferedOneLevelAtATime()
        {
            const string row = nameof(CheckLeveledRefitIsOfferedOneLevelAtATime);
            ShipUpgradeDefinition definition = TestUpgrade(
                (ShipUpgradeId)90, 3, levelPriceMultipliers: new[] { 1f, 1.5f, 2.25f });
            using var catalog = ShipUpgradeCatalog.OverrideForTests(definition);
            var ledger = new RefitLedger();

            ShipUpgradePurchaseResult Evaluate(int requestedLevel)
            {
                return RefitPurchaseRules.Evaluate(new RefitPurchaseContext(
                    upgrade: definition.Id, enabled: true, quotaUnlocked: true, inOrbit: true,
                    modInstalled: true, currentLevel: ledger.LevelOf(definition.Id), requestedLevel: requestedLevel,
                    terminalPresent: true, cost: RefitPricing.PriceFor(definition, 400, ledger.LevelOf(definition.Id), requestedLevel), credits: 900));
            }

            for (int requested = 0; requested <= 4; requested++)
            {
                Assert(RefitPurchaseRules.IsRequestableLevel(definition, ledger.LevelOf(definition.Id), requested)
                       == (requested == 1),
                    row + ": an unowned sequential refit must offer only level 1 (requested " + requested + ").");
            }
            Assert(Evaluate(1) == ShipUpgradePurchaseResult.Success,
                row + ": the host must accept level 1 for an unowned sequential refit.");
            Assert(Evaluate(2) == ShipUpgradePurchaseResult.NotAvailable,
                row + ": the host must refuse skipping directly to level 2.");

            Assert(ledger.SetLevel(definition.Id, 1) && ledger.LevelOf(definition.Id) == 1,
                row + ": purchasing level 1 must store level 1.");
            Assert(RefitPurchaseRules.IsRequestableLevel(definition, ledger.LevelOf(definition.Id), 2)
                   && Evaluate(2) == ShipUpgradePurchaseResult.Success,
                row + ": owning level 1 must make level 2 purchasable.");

            Assert(ledger.SetLevel(definition.Id, 3) && ledger.LevelOf(definition.Id) == 3,
                row + ": the ledger must accept the maximum level.");
            foreach (int requested in new[] { 3, 4 })
            {
                Assert(!RefitPurchaseRules.IsRequestableLevel(definition, ledger.LevelOf(definition.Id), requested)
                       && Evaluate(requested) == ShipUpgradePurchaseResult.NotAvailable,
                    row + ": a maxed sequential refit must refuse level " + requested + ".");
            }
            Assert(!ledger.SetLevel(definition.Id, 4) && ledger.LevelOf(definition.Id) == 3,
                row + ": refusing a level above MaxLevel must preserve the owned level.");

            int[] expectedPrices = { 400, 600, 900 };
            for (int level = 1; level <= expectedPrices.Length; level++)
            {
                Assert(RefitPricing.PriceFor(definition, 400, ledger.LevelOf(definition.Id), level) == expectedPrices[level - 1],
                    row + ": level " + level + " must cost " + expectedPrices[level - 1] + " credits from its multiplier.");
            }
        }

        private static void CheckV1SaveDecodesAsLevelOne()
        {
            const string row = nameof(CheckV1SaveDecodesAsLevelOne);
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.WiderShip, out ShipUpgradeDefinition wider),
                row + ": the persisted Wider Ship refit must be available.");
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.TwoStoryShip, out ShipUpgradeDefinition twoStory),
                row + ": the persisted Two-Story Ship refit must be available.");
            ShipUpgradeDefinition definition = TestUpgrade((ShipUpgradeId)90, 3);
            using var catalog = ShipUpgradeCatalog.OverrideForTests(wider, twoStory, definition);

            Assert(RefitSaveCodec.Decode("1;2").Select(entry => (entry.Id, entry.Level)).SequenceEqual(
                    new[] { (ShipUpgradeId.WiderShip, 1), (ShipUpgradeId.TwoStoryShip, 1) }),
                row + ": a v1 save must decode both persisted refits at level 1.");

            const string saved = "v2;1:1;2:1;90:3";
            var expected = new[] { (ShipUpgradeId.WiderShip, 1), (ShipUpgradeId.TwoStoryShip, 1), (definition.Id, 3) };
            IReadOnlyList<RefitLevel> decoded = RefitSaveCodec.Decode(saved);
            Assert(decoded.Select(entry => (entry.Id, entry.Level)).SequenceEqual(expected),
                row + ": v2 decoding must preserve every id and its level, including level 3.");
            var ledger = new RefitLedger();
            foreach (RefitLevel entry in decoded)
                ledger.SetLevel(entry.Id, entry.Level);
            string encoded = RefitSaveCodec.Encode(ledger);
            Assert(encoded == saved,
                row + ": v2 saves must encode every id and level as v2;1:1;2:1;90:3.");
            Assert(RefitSaveCodec.Decode(encoded).Select(entry => (entry.Id, entry.Level)).SequenceEqual(expected),
                row + ": a v2 encode/decode round-trip must preserve every owned level.");
        }

        private static void CheckWireRoundTripKeepsLevels()
        {
            const string row = nameof(CheckWireRoundTripKeepsLevels);
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.WiderShip, out ShipUpgradeDefinition wider),
                row + ": the persisted Wider Ship refit must be available.");
            ShipUpgradeDefinition definition = TestUpgrade((ShipUpgradeId)90, 4);
            ShipUpgradeDefinition unowned = TestUpgrade((ShipUpgradeId)91, 3);
            using var catalog = ShipUpgradeCatalog.OverrideForTests(wider, definition, unowned);
            var host = new RefitLedger();
            host.SetLevel(definition.Id, 4);
            host.SetLevel(wider.Id, 1);
            var offers = new[] { new RefitOffer(definition.Id, 400), new RefitOffer(wider.Id, 500), new RefitOffer(unowned.Id, 0) };

            int[] wire = RefitStateMessage.FromHost(
                host, offers, ShipLayoutType.Vanilla, ShipLayoutType.Wider, false, true).ToWire();
            Assert(RefitStateMessage.TryFromWire(wire, out RefitStateMessage message),
                row + ": a host snapshot with mixed levels must be accepted.");
            Assert(message.Owned.Select(entry => (entry.Id, entry.Level))
                    .SequenceEqual(host.Levels.Select(entry => (entry.Id, entry.Level))),
                row + ": a wire round-trip must preserve every owned id and level.");
            Assert(message.Offered.Count == offers.Length,
                row + ": a wire round-trip must preserve the complete host offer set.");
            foreach (RefitOffer offer in offers)
            {
                Assert(message.TryGetOffer(offer.Id, out int price) && price == offer.Price,
                    row + ": a wire round-trip must preserve the level-one offer price for id " + (int)offer.Id + ".");
            }
            Assert(message.Applied == ShipLayoutType.Vanilla && message.Target == ShipLayoutType.Wider
                   && !message.RefitActive && message.RefitDue,
                row + ": level snapshots must preserve the host's applied, target and pending-refit state.");
        }

        private static void CheckLateJoinSnapshotReproducesLevels()
        {
            const string row = nameof(CheckLateJoinSnapshotReproducesLevels);
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.WiderShip, out ShipUpgradeDefinition wider),
                row + ": the persisted Wider Ship refit must be available.");
            ShipUpgradeDefinition definition = TestUpgrade((ShipUpgradeId)90, 3);
            ShipUpgradeDefinition unowned = TestUpgrade((ShipUpgradeId)91, 4);
            using var catalog = ShipUpgradeCatalog.OverrideForTests(wider, definition, unowned);
            var host = new RefitLedger();
            host.SetLevel(definition.Id, 3);
            host.SetLevel(wider.Id, 1);
            var client = new RefitLedger();
            var sync = new RefitJoinSync();

            Assert(!sync.HasHostState && client.Count == 0,
                row + ": a joining client must begin without host state or owned levels.");
            Assert(sync.ShouldRequest(0f),
                row + ": a joining client must send a RefitStateRequest.");
            int[] answer = RefitStateMessage.FromHost(
                host, Array.Empty<RefitOffer>(), ShipLayoutType.Wider, ShipLayoutType.Wider, false, false).ToWire();
            Assert(RefitStateMessage.TryFromWire(answer, out RefitStateMessage message),
                row + ": the host's RefitStateRequest answer must decode.");
            client.ReplaceWith(message.Owned);
            sync.OnHostState();

            foreach (ShipUpgradeDefinition entry in ShipUpgradeCatalog.All)
            {
                Assert(client.LevelOf(entry.Id) == host.LevelOf(entry.Id),
                    row + ": the joining client must reproduce the host level for id " + (int)entry.Id + ".");
            }
            Assert(sync.HasHostState,
                row + ": applying the host snapshot must mark host state as received.");
            Assert(!sync.ShouldRequest(100f),
                row + ": applying the host snapshot must stop join requests.");
        }

        private static void CheckFiringResetsLevelsToZero()
        {
            const string row = nameof(CheckFiringResetsLevelsToZero);
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.WiderShip, out ShipUpgradeDefinition wider),
                row + ": the persisted Wider Ship refit must be available.");
            ShipUpgradeDefinition definition = TestUpgrade((ShipUpgradeId)90, 3);
            using var catalog = ShipUpgradeCatalog.OverrideForTests(wider, definition);
            var host = new RefitLedger();
            host.SetLevel(definition.Id, 3);
            host.SetLevel(wider.Id, 1);
            var client = new RefitLedger();
            client.ReplaceWith(host.Levels);

            Assert(host.Clear(), row + ": firing must clear the host's owned levels.");
            foreach (ShipUpgradeDefinition entry in ShipUpgradeCatalog.All)
            {
                Assert(host.LevelOf(entry.Id) == 0,
                    row + ": firing must reset the host level to zero for id " + (int)entry.Id + ".");
            }
            Assert(RefitSaveCodec.Encode(host) == "v2",
                row + ": firing must persist the empty v2 save.");

            int[] broadcast = RefitStateMessage.FromHost(
                host, Array.Empty<RefitOffer>(), ShipLayoutType.Wider, ShipLayoutType.Vanilla, false, false).ToWire();
            Assert(RefitStateMessage.TryFromWire(broadcast, out RefitStateMessage message),
                row + ": the firing reset snapshot must decode.");
            client.ReplaceWith(message.Owned);
            foreach (ShipUpgradeDefinition entry in ShipUpgradeCatalog.All)
            {
                Assert(client.LevelOf(entry.Id) == 0,
                    row + ": the firing broadcast must clear the client's previous level for id " + (int)entry.Id + ".");
            }
        }

        private static void CheckRefitEffectSeesEveryLifecycleLevel()
        {
            const string row = nameof(CheckRefitEffectSeesEveryLifecycleLevel);
            ShipUpgradeDefinition definition = TestUpgrade((ShipUpgradeId)90, 3);
            using var catalog = ShipUpgradeCatalog.OverrideForTests(
                definition, TestUpgrade((ShipUpgradeId)91, 1), TestUpgrade((ShipUpgradeId)92, 1));
            RefitEffects.Clear();
            try
            {
                var effect = new RecordingRefitEffect(definition.Id);
                Assert(RefitEffects.Register(effect) && !RefitEffects.Register(effect) && RefitEffects.All.Count == 1,
                    row + ": registering the same effect instance twice must keep one registration.");
                var hostContext = new RefitEffectContext(true, null, null, ShipLayoutType.Vanilla);
                var clientContext = new RefitEffectContext(false, null, null, ShipLayoutType.Vanilla);
                Func<ShipUpgradeId, bool> offered = _ => true;
                var host = new RefitLedger();
                host.SetLevel(definition.Id, 2);
                RefitEffects.ApplyAll(host, offered, in hostContext);

                var loadedHost = new RefitLedger();
                loadedHost.ReplaceWith(RefitSaveCodec.Decode(RefitSaveCodec.Encode(host)));
                RefitEffects.ApplyAll(loadedHost, offered, in hostContext);

                int[] wire = RefitStateMessage.FromHost(
                    loadedHost, Array.Empty<RefitOffer>(), ShipLayoutType.Vanilla, ShipLayoutType.Vanilla, false, false).ToWire();
                Assert(RefitStateMessage.TryFromWire(wire, out RefitStateMessage message),
                    row + ": the effect's late-join level snapshot must decode.");
                var client = new RefitLedger();
                client.ReplaceWith(message.Owned);
                RefitEffects.ApplyAll(client, offered, in clientContext);

                loadedHost.Clear();
                RefitEffects.ApplyAll(loadedHost, offered, in hostContext);
                Assert(effect.AppliedLevels.SequenceEqual(new[] { 2, 2, 2, 0 }),
                    row + ": effects must receive levels [2, 2, 2, 0] for grant, save/load, late join and firing.");

                int registrations = RefitEffects.All.Count;
                RefitEffects.ApplyAll(loadedHost, offered, in hostContext);
                Assert(effect.AppliedLevels.SequenceEqual(new[] { 2, 2, 2, 0, 0 }),
                    row + ": repeated ApplyAll must call the effect again with the unchanged level.");
                Assert(RefitEffects.All.Count == registrations,
                    row + ": repeated ApplyAll must not change the effect registry.");

                var throwing = new RecordingRefitEffect((ShipUpgradeId)91, throwOnApply: true);
                var afterFailure = new RecordingRefitEffect((ShipUpgradeId)92);
                RefitEffects.Register(throwing);
                RefitEffects.Register(afterFailure);
                RefitEffects.ApplyAll(loadedHost, offered, in hostContext);
                Assert(throwing.AppliedLevels.SequenceEqual(new[] { 0 }) && afterFailure.AppliedLevels.SequenceEqual(new[] { 0 }),
                    row + ": a throwing effect must not stop a later effect from receiving its level.");
            }
            finally
            {
                RefitEffects.Clear();
            }
        }

        // A joining client without a local save must request and mirror host ownership and
        // applied geometry, without accepting a truncated snapshot or requesting forever.
        private static void CheckClientWithoutSaveReceivesHostOwnedSetOnJoin()
        {
            const string row = nameof(CheckClientWithoutSaveReceivesHostOwnedSetOnJoin);
            var host = new RefitLedger();
            host.ReplaceWith(RefitSaveCodec.Decode("1;2"));
            var client = new RefitLedger();
            var sync = new RefitJoinSync();

            Assert(client.Count == 0, row + ": the client starts without a local refit save.");
            Assert(sync.ShouldRequest(0f), row + ": a fresh client must request host state immediately.");
            Assert(!sync.ShouldRequest(0.5f), row + ": an unanswered request must respect the retry interval.");
            Assert(sync.ShouldRequest(2.5f), row + ": an unanswered request must be retried.");

            IReadOnlyList<RefitOffer> offers = RefitPurchaseRules.BuildOffers(
                id => true, id => true, id => id == ShipUpgradeId.WiderShip ? 500 : 750);
            int[] wire = RefitStateMessage.FromHost(
                host, offers, ShipLayoutType.Wider, ShipLayoutType.WiderAndTwoStory, false, true).ToWire();
            Assert(RefitStateMessage.TryFromWire(wire, out RefitStateMessage message),
                row + ": a complete host snapshot must be accepted.");
            client.ReplaceWith(message.Owned);
            sync.OnHostState();

            Assert(client.Owns(ShipUpgradeId.WiderShip) && client.Owns(ShipUpgradeId.TwoStoryShip),
                row + ": both host-owned refits must reach the client without a local save.");
            Assert(message.Applied == ShipLayoutType.Wider,
                row + ": the client must receive the host's applied layout.");
            Assert(message.RefitDue, row + ": the client must receive the host's pending-refit decision.");
            Assert(message.TryGetOffer(ShipUpgradeId.WiderShip, out int widerPrice) && widerPrice == 500,
                row + ": the client must receive the host's Wider Ship offer and price.");
            Assert(message.TryGetOffer(ShipUpgradeId.TwoStoryShip, out int twoStoryPrice) && twoStoryPrice == 750,
                row + ": the client must receive the host's Two-Story Ship offer and price.");
            Assert(!sync.ShouldRequest(100f), row + ": requests must stop after host state arrives.");

            var truncated = new int[wire.Length - 1];
            Array.Copy(wire, truncated, truncated.Length);
            Assert(!RefitStateMessage.TryFromWire(truncated, out _),
                row + ": a truncated host snapshot must be refused.");
        }

        // Purchased refits must survive a host save/load, while malformed and duplicate
        // save tokens cannot invent upgrades or duplicate ownership.
        private static void CheckHostSaveRoundTripsBothRefits()
        {
            const string row = nameof(CheckHostSaveRoundTripsBothRefits);
            var host = new RefitLedger();
            host.SetLevel(ShipUpgradeId.TwoStoryShip, 1);
            host.SetLevel(ShipUpgradeId.WiderShip, 1);
            string encoded = RefitSaveCodec.Encode(host);
            Assert(encoded == "v2;1:1;2:1", row + ": host saves must use v2 with ascending invariant upgrade IDs and levels.");

            var restored = new RefitLedger();
            restored.ReplaceWith(RefitSaveCodec.Decode(encoded));
            Assert(restored.LevelOf(ShipUpgradeId.WiderShip) == 1 && restored.LevelOf(ShipUpgradeId.TwoStoryShip) == 1,
                row + ": both purchased refits must survive save/load.");
            Assert(restored.Count == 2, row + ": save/load must restore exactly two owned refits.");
            IReadOnlyList<RefitLevel> v1 = RefitSaveCodec.Decode("2;1;1;99;x; ");
            Assert(v1.Select(entry => entry.Id).SequenceEqual(
                    new[] { ShipUpgradeId.WiderShip, ShipUpgradeId.TwoStoryShip })
                   && v1.All(entry => entry.Level == 1),
                row + ": malformed, unknown and duplicate tokens must not change the owned set.");

            var empty = new RefitLedger();
            var restoredEmpty = new RefitLedger();
            restoredEmpty.ReplaceWith(RefitSaveCodec.Decode(RefitSaveCodec.Encode(empty)));
            Assert(restoredEmpty.Count == 0, row + ": an empty host save must restore no refits.");
        }

        // A purchase request must not spend credits outside orbit, for a missing layout
        // mod or a refit already owned, and affordability must include exact-price credits.
        private static void CheckClientPurchaseRefusedOutsideOrbitOrWithoutMod()
        {
            const string row = nameof(CheckClientPurchaseRefusedOutsideOrbitOrWithoutMod);
            RefitPurchaseContext Context(
                bool inOrbit = true, bool modInstalled = true, int currentLevel = 0, int credits = 1000)
            {
                return new RefitPurchaseContext(
                    upgrade: ShipUpgradeId.WiderShip,
                    enabled: true,
                    quotaUnlocked: true,
                    inOrbit: inOrbit,
                    modInstalled: modInstalled,
                    currentLevel: currentLevel,
                    requestedLevel: 1,
                    terminalPresent: true,
                    cost: 500,
                    credits: credits);
            }

            Assert(RefitPurchaseRules.Evaluate(Context()) == ShipUpgradePurchaseResult.Success,
                row + ": an unlocked, installed refit in orbit must be purchasable.");
            Assert(RefitPurchaseRules.Evaluate(Context(inOrbit: false)) == ShipUpgradePurchaseResult.NotInOrbit,
                row + ": the host must refuse a request outside orbit.");
            Assert(RefitPurchaseRules.Evaluate(Context(modInstalled: false)) == ShipUpgradePurchaseResult.ModNotInstalled,
                row + ": the host must refuse a refit whose layout mod is absent.");
            Assert(RefitPurchaseRules.Evaluate(Context(currentLevel: 1)) == ShipUpgradePurchaseResult.NotAvailable,
                row + ": a refit already owned must not be purchased again.");
            Assert(RefitPurchaseRules.Evaluate(Context(credits: 499)) == ShipUpgradePurchaseResult.NotEnoughCredits,
                row + ": credits below the price must be refused.");
            Assert(RefitPurchaseRules.Evaluate(Context(credits: 500)) == ShipUpgradePurchaseResult.Success,
                row + ": credits equal to the price must be sufficient.");
        }

        // A host-disabled refit must neither spend credits nor appear in a client's
        // offers, even when the client's local configuration would enable it.
        private static void CheckDisabledRefitIsRefusedAndNotOffered()
        {
            const string row = nameof(CheckDisabledRefitIsRefusedAndNotOffered);
            var disabled = new RefitPurchaseContext(
                upgrade: ShipUpgradeId.WiderShip,
                enabled: false,
                quotaUnlocked: true,
                inOrbit: true,
                modInstalled: true,
                currentLevel: 0,
                requestedLevel: 1,
                terminalPresent: true,
                cost: 500,
                credits: 1000);
            Assert(RefitPurchaseRules.Evaluate(in disabled) == ShipUpgradePurchaseResult.NotAvailable,
                row + ": the host must refuse an otherwise valid purchase of a disabled refit.");

            IReadOnlyList<RefitOffer> offers = RefitPurchaseRules.BuildOffers(
                id => id != ShipUpgradeId.WiderShip, id => true, id => 750);

            int[] wire = RefitStateMessage.FromHost(
                new RefitLedger(), offers, ShipLayoutType.Vanilla, ShipLayoutType.Vanilla, false, false).ToWire();
            Assert(RefitStateMessage.TryFromWire(wire, out RefitStateMessage message),
                row + ": the host's filtered offers must survive a wire round-trip.");
            Assert(!message.TryGetOffer(ShipUpgradeId.WiderShip, out _),
                row + ": a client must not receive an offer for the host-disabled Wider Ship refit.");
            Assert(message.TryGetOffer(ShipUpgradeId.TwoStoryShip, out int price) && price == 750,
                row + ": the client must receive the enabled Two-Story Ship refit at the host's price.");
        }

        // An upgrade's RequiredModGuid gates it through the one predicate the host passes to
        // BuildOffers and Evaluate and the terminal listing negates: with its mod absent it is
        // neither offered nor sold, with it loaded both, and an upgrade naming no mod is never
        // gated. Its ModNotInstalled refusal names its own mod. The shipped layout refits keep
        // their own mods' GUIDs and their refusal text.
        private static void CheckRequiredModGatesDynamicUpgrade()
        {
            const string row = nameof(CheckRequiredModGatesDynamicUpgrade);
            const string requiredGuid = "test.required.mod";
            var gated = new ShipUpgradeDefinition(
                (ShipUpgradeId)90, "GATED REFIT", "Regression refit.", string.Empty, "G", "Gated Refit", 400,
                requiredModName: "Test Thing", requiredModGuid: requiredGuid, maxLevel: 1);
            ShipUpgradeDefinition ungated = TestUpgrade((ShipUpgradeId)91, 1);

            IReadOnlyList<RefitOffer> Offers() =>
                RefitPurchaseRules.BuildOffers(id => true, RefitModPresence.IsRequiredModPresent, id => 400);

            ShipUpgradePurchaseResult Evaluate(ShipUpgradeId id) =>
                RefitPurchaseRules.Evaluate(new RefitPurchaseContext(
                    upgrade: id,
                    enabled: true,
                    quotaUnlocked: true,
                    inOrbit: true,
                    modInstalled: RefitModPresence.IsRequiredModPresent(id),
                    currentLevel: 0,
                    requestedLevel: 1,
                    terminalPresent: true,
                    cost: 400,
                    credits: 1000));

            using (ShipUpgradeCatalog.OverrideForTests(gated, ungated))
            {
                // Every other GUID answers the opposite, so looking up anything but
                // RequiredModGuid flips the verdict.
                using (RefitModPresence.OverrideForTests(guid => guid != requiredGuid))
                {
                    IReadOnlyList<RefitOffer> offers = Offers();
                    Assert(!offers.Any(offer => offer.Id == gated.Id),
                        row + ": an upgrade whose required mod is absent must not be offered.");
                    Assert(Evaluate(gated.Id) == ShipUpgradePurchaseResult.ModNotInstalled,
                        row + ": the host must refuse an upgrade whose required mod is absent.");
                    Assert(offers.Any(offer => offer.Id == ungated.Id) && Evaluate(ungated.Id) == ShipUpgradePurchaseResult.Success,
                        row + ": an upgrade naming no mod must be offered and sold.");
                    Assert(RefitModPresence.IsRequiredModPresent((ShipUpgradeId)99),
                        row + ": an id the catalogue does not hold needs no mod.");
                }

                using (RefitModPresence.OverrideForTests(guid => guid == requiredGuid))
                {
                    IReadOnlyList<RefitOffer> offers = Offers();
                    Assert(offers.Any(offer => offer.Id == gated.Id),
                        row + ": an upgrade whose required mod is loaded must be offered.");
                    Assert(Evaluate(gated.Id) == ShipUpgradePurchaseResult.Success,
                        row + ": an upgrade whose required mod is loaded must pass the mod check.");
                    Assert(offers.Any(offer => offer.Id == ungated.Id) && Evaluate(ungated.Id) == ShipUpgradePurchaseResult.Success,
                        row + ": an upgrade naming no mod must not depend on any plugin's presence.");
                }
            }

            Assert(gated.MissingModText == "REQUIRES TEST THING MOD.",
                row + ": a new upgrade's missing-mod refusal must name its own mod, got '" + gated.MissingModText + "'.");
            Assert(ungated.MissingModText == ShipUpgradeDefinition.UnnamedMissingModText,
                row + ": an upgrade naming no mod must fall back to the unnamed refusal, got '" + ungated.MissingModText + "'.");

            foreach ((ShipUpgradeId id, string guid, string missingModText) in new[]
                     {
                         (ShipUpgradeId.WiderShip, "mborsh.WiderShipMod", "REQUIRES WIDER SHIP MOD."),
                         (ShipUpgradeId.TwoStoryShip, "MelanieMelicious.2StoryShip", "REQUIRES 2 STORY SHIP MOD."),
                     })
            {
                using (RefitModPresence.OverrideForTests(candidate => candidate != guid))
                    Assert(!RefitModPresence.IsRequiredModPresent(id),
                        row + ": " + id + " must be gated on " + guid + ".");
                using (RefitModPresence.OverrideForTests(candidate => candidate == guid))
                    Assert(RefitModPresence.IsRequiredModPresent(id),
                        row + ": " + id + " must be available once " + guid + " is loaded.");
                Assert(ShipUpgradeCatalog.TryGet(id, out ShipUpgradeDefinition shipped) && shipped.MissingModText == missingModText,
                    row + ": " + id + " must keep its refusal text '" + missingModText + "'.");
            }
        }

        // After firing or a failed refit, cross-grades and repeated failures must not
        // leave the ship unable to depart.
        private static void CheckFiredCrossGradeNeverBlocksTheLever()
        {
            const string row = nameof(CheckFiredCrossGradeNeverBlocksTheLever);
            Assert(!RefitLayoutRules.IsRefitDue(
                    ShipLayoutType.TwoStory, ShipLayoutType.Wider, ShipLayoutType.Vanilla),
                row + ": replacing a built Two-Story refit with Wider must wait for a clean ship load.");
            Assert(!RefitLayoutRules.IsRefitDue(
                    ShipLayoutType.TwoStory, ShipLayoutType.Vanilla, ShipLayoutType.Vanilla),
                row + ": clearing ownership after firing must not block departure to remove built geometry.");
            Assert(RefitLayoutRules.IsRefitDue(
                    ShipLayoutType.Wider, ShipLayoutType.WiderAndTwoStory, ShipLayoutType.Vanilla),
                row + ": adding a second story to a built Wider refit must still queue a refit.");
            Assert(RefitLayoutRules.IsRefitDue(
                    ShipLayoutType.Vanilla, ShipLayoutType.Wider, ShipLayoutType.Vanilla),
                row + ": an unapplied Wider refit must still queue its initial installation.");
            Assert(!RefitLayoutRules.IsRefitDue(
                    ShipLayoutType.Vanilla, ShipLayoutType.Wider, ShipLayoutType.Wider),
                row + ": a failed target must not block every subsequent departure attempt.");
            Assert(!RefitLayoutRules.IsRefitDue(
                    ShipLayoutType.Wider, ShipLayoutType.Wider, ShipLayoutType.Vanilla),
                row + ": an already applied refit must not block departure.");
        }

        // Disconnect must unpublish refit services and detach message handlers even when
        // one release throws; repeating teardown must not detach the same handler twice.
        private static void CheckTeardownLeavesNoRefitRegistrations()
        {
            const string row = nameof(CheckTeardownLeavesNoRefitRegistrations);
            ModuleCapabilityRegistry.ResetForTests();
            QuotaUnlockCatalogs.ResetForTests();
            var scope = new RefitRegistrations();
            try
            {
                var state = new FakeUpgradeStateProvider();
                var unlocks = new FakeExternalQuotaUnlockSource();
                string[] catalogIds = { "WiderShip", "TwoStoryShip" };
                Func<IReadOnlyList<string>> catalog = () => catalogIds;
                RefitProviderRegistration.Register(scope, state, unlocks, catalog);
                int messagesReleased = 0;
                scope.Add("refit messages", () => messagesReleased++);
                var releaseFailure = new InvalidOperationException("Refit release failed.");
                scope.Add("throwing refit registration", () => throw releaseFailure);

                Assert(ModuleCapabilityRegistry.TryGet(
                           ModuleCapabilities.ShipUpgradeState, out IShipUpgradeStateProvider registeredState)
                       && ReferenceEquals(registeredState, state),
                    row + ": the ship-upgrade capability must resolve to this scope's provider.");
                Assert(ModuleCapabilityRegistry.TryGet(
                           ModuleCapabilities.ExternalQuotaUnlocks, out IExternalQuotaUnlockSource registeredUnlocks)
                       && ReferenceEquals(registeredUnlocks, unlocks),
                    row + ": the external-unlock capability must resolve to this scope's provider.");
                Assert(QuotaUnlockCatalogs.RegisteredCategories.Contains(QuotaUnlockCategories.ShipUpgrade)
                       && QuotaUnlockCatalogs.GetStableIds(QuotaUnlockCategories.ShipUpgrade).SequenceEqual(catalogIds),
                    row + ": the ship-upgrade catalogue must be registered and readable.");

                int errors = 0;
                string failedEntry = null;
                Exception reportedFailure = null;
                int released = scope.ReleaseAll((name, error) =>
                {
                    errors++;
                    failedEntry = name;
                    reportedFailure = error;
                });

                Assert(released == 5, row + ": teardown must attempt all three providers and both extra releases.");
                Assert(scope.Count == 0, row + ": teardown must leave no registrations in the scope.");
                Assert(!ModuleCapabilityRegistry.TryGet<IShipUpgradeStateProvider>(
                        ModuleCapabilities.ShipUpgradeState, out _),
                    row + ": the ship-upgrade capability must be gone after teardown.");
                Assert(!ModuleCapabilityRegistry.TryGet<IExternalQuotaUnlockSource>(
                        ModuleCapabilities.ExternalQuotaUnlocks, out _),
                    row + ": the external-unlock capability must be gone after teardown.");
                Assert(!QuotaUnlockCatalogs.RegisteredCategories.Contains(QuotaUnlockCategories.ShipUpgrade)
                       && QuotaUnlockCatalogs.GetStableIds(QuotaUnlockCategories.ShipUpgrade).Count == 0,
                    row + ": the ship-upgrade catalogue source must be gone after teardown.");
                Assert(messagesReleased == 1, row + ": message handlers must be detached exactly once.");
                Assert(errors == 1 && failedEntry == "throwing refit registration"
                       && ReferenceEquals(reportedFailure, releaseFailure),
                    row + ": the throwing release must be reported exactly once without stopping teardown.");
                Assert(scope.ReleaseAll() == 0, row + ": a second teardown must have no releases to run.");
                Assert(messagesReleased == 1, row + ": a second teardown must not detach message handlers again.");
            }
            finally
            {
                scope.ReleaseAll();
                QuotaUnlockCatalogs.ResetForTests();
                ModuleCapabilityRegistry.ResetForTests();
            }
        }

        private static ShipUpgradeDefinition TestUpgrade(
            ShipUpgradeId id, int maxLevel, bool selectableLevels = false, IReadOnlyList<float> levelPriceMultipliers = null)
        {
            return new ShipUpgradeDefinition(
                id, "TEST REFIT", "Regression refit.", string.Empty, "T", "Test Refit", 400,
                maxLevel: maxLevel, selectableLevels: selectableLevels, levelPriceMultipliers: levelPriceMultipliers);
        }

        private sealed class RecordingRefitEffect : IRefitEffect
        {
            private readonly bool _throwOnApply;

            public RecordingRefitEffect(ShipUpgradeId id, bool throwOnApply = false)
            {
                Id = id;
                _throwOnApply = throwOnApply;
            }

            public ShipUpgradeId Id { get; }
            public List<int> AppliedLevels { get; } = new List<int>();

            public void Apply(int level, RefitEffectContext context)
            {
                AppliedLevels.Add(level);
                if (_throwOnApply)
                    throw new InvalidOperationException("Regression effect failed.");
            }
        }

        private sealed class FakeUpgradeStateProvider : IShipUpgradeStateProvider
        {
            public int GetUpgradeLevel(string upgradeKey) =>
                upgradeKey == "WiderShip" || upgradeKey == "TwoStoryShip" ? 1 : 0;

            public string CurrentLayoutName => "WiderAndTwoStory";
        }

        private sealed class FakeExternalQuotaUnlockSource : IExternalQuotaUnlockSource
        {
            public IReadOnlyList<string> GetUnlockedAtQuota(string category, int completedQuotas) =>
                Array.Empty<string>();
        }

        private static IEnumerable<CustomAttributeHandle> PluginTypeAttributes(MetadataReader reader)
        {
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                if (reader.GetString(type.Name) != "ShipSystemsPlugin")
                    continue;
                foreach (CustomAttributeHandle attribute in type.GetCustomAttributes())
                    yield return attribute;
            }
        }

        internal static string AttributeTypeName(MetadataReader reader, CustomAttribute attribute)
        {
            switch (attribute.Constructor.Kind)
            {
                case HandleKind.MemberReference:
                    MemberReference member = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                    return member.Parent.Kind == HandleKind.TypeReference
                        ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)member.Parent).Name)
                        : string.Empty;
                case HandleKind.MethodDefinition:
                    MethodDefinition method = reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor);
                    return reader.GetString(reader.GetTypeDefinition(method.GetDeclaringType()).Name);
                default:
                    return string.Empty;
            }
        }

        // Only the primitive/enum shapes BepInDependency's and HarmonyPatch/HarmonyPriority's
        // constructors use need real answers. Type references keep their full name so a typeof
        // argument decodes as System.Type rather than as an enum.
        internal sealed class AttributeTypeProvider : ICustomAttributeTypeProvider<string>
        {
            public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
            public string GetSystemType() => "System.Type";
            public string GetSZArrayType(string elementType) => elementType + "[]";
            public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => "def";
            public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
            {
                TypeReference type = reader.GetTypeReference(handle);
                string name = reader.GetString(type.Name);
                return type.Namespace.IsNil ? name : reader.GetString(type.Namespace) + "." + name;
            }
            public string GetTypeFromSerializedName(string name) => name;
            public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
            public bool IsSystemType(string type) => type == "System.Type";
        }
    }
}
