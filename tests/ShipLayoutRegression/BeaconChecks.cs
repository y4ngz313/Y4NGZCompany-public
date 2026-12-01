using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Upgrades.Beacon;
using static Checks;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    // #1560 S6: shipped catalogue/save compatibility and the Unity-free roof-light presentation.
    internal static class BeaconChecks
    {
        internal static void Run()
        {
            int failed = 0;
            failed += RunRow("CheckBeaconCatalogueEntry", CheckBeaconCatalogueEntry);
            failed += RunRow("CheckBeaconSaveRoundTrip", CheckBeaconSaveRoundTrip);
            failed += RunRow("CheckSavesWithoutBeaconStillLoad", CheckSavesWithoutBeaconStillLoad);
            failed += RunRow("CheckBeaconLevelOneBrightens", CheckBeaconLevelOneBrightens);
            failed += RunRow("CheckBeaconLevelTwoSweeps", CheckBeaconLevelTwoSweeps);
            failed += RunRow("CheckBeaconLevelZeroRestoresVanilla", CheckBeaconLevelZeroRestoresVanilla);
            failed += RunRow("CheckBeaconLightsOffGate", CheckBeaconLightsOffGate);
            failed += RunRow("CheckBeaconPowerDownGate", CheckBeaconPowerDownGate);
            failed += RunRow("CheckBeaconReattachRecaptures", CheckBeaconReattachRecaptures);
            failed += RunRow("CheckBeaconHiddenPostSkipsWrites", CheckBeaconHiddenPostSkipsWrites);
            failed += RunRow("CheckBeaconPartialLossRestoresSurvivors", CheckBeaconPartialLossRestoresSurvivors);
            if (failed > 0)
            {
                throw new InvalidOperationException($"Beacon regression checks failed ({failed} of 11 rows).");
            }

            Console.WriteLine("Beacon regression checks passed (11 rows).");
        }

        private static int RunRow(string rowName, Action row)
        {
            try
            {
                row();
                return 0;
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine("FAIL " + ex.Message);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + rowName + ": " + ex.GetType().Name + ": " + ex.Message);
            }

            return 1;
        }

        private static void CheckBeaconCatalogueEntry()
        {
            const string row = nameof(CheckBeaconCatalogueEntry);
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.Beacon, out ShipUpgradeDefinition definition),
                row + ": the shipped catalogue must contain Brighter Floodlights.");
            Assert((int)ShipUpgradeId.Beacon == 9,
                row + ": Beacon = 9 is a persisted/wire value and must not move.");
            Assert(definition.Title == "BRIGHTER FLOODLIGHTS" && definition.ConfigName == "Beacon",
                row + ": the display title is BRIGHTER FLOODLIGHTS and the config key stem stays Beacon.");
            Assert(definition.MaxLevel == 2 && !definition.SelectableLevels,
                row + ": Brighter Floodlights must have two sequential purchase levels.");
            Assert(RefitPricing.PriceFor(definition, definition.DefaultPrice, 0, 1) == 250,
                row + ": level 1 must cost 250 credits at the default price.");
            Assert(RefitPricing.PriceFor(definition, definition.DefaultPrice, 1, 2) == 400,
                row + ": level 2 must cost 400 credits at the default price.");
        }

        private static void CheckBeaconSaveRoundTrip()
        {
            const string row = nameof(CheckBeaconSaveRoundTrip);
            foreach (int level in new[] { 1, 2 })
            {
                var owned = new RefitLedger();
                Assert(owned.SetLevel(ShipUpgradeId.Beacon, level)
                       && owned.SetLevel(ShipUpgradeId.WiderShip, 1)
                       && owned.SetLevel(ShipUpgradeId.FuelEfficiency, 3),
                    row + ": the ledger must accept Beacon level " + level + " alongside the existing refits.");
                string encoded = RefitSaveCodec.Encode(owned);
                Assert(encoded == "v2;1:1;7:3;9:" + level,
                    row + ": the v2 save must retain Beacon as 9:" + level + " and the other owned levels.");

                var loaded = new RefitLedger();
                loaded.ReplaceWith(RefitSaveCodec.Decode(encoded));
                Assert(loaded.Count == 3 && loaded.LevelOf(ShipUpgradeId.Beacon) == level
                       && loaded.LevelOf(ShipUpgradeId.WiderShip) == 1
                       && loaded.LevelOf(ShipUpgradeId.FuelEfficiency) == 3,
                    row + ": decode and ledger replacement must preserve Beacon level " + level + " and both other refits.");
            }
        }

        private static void CheckSavesWithoutBeaconStillLoad()
        {
            const string row = nameof(CheckSavesWithoutBeaconStillLoad);
            ShipUpgradeId[] ids =
            {
                ShipUpgradeId.WiderShip, ShipUpgradeId.TwoStoryShip, ShipUpgradeId.PaintJobs,
                ShipUpgradeId.ShipCameras, ShipUpgradeId.BatteryShield, ShipUpgradeId.FlashlightShelf,
                ShipUpgradeId.FuelEfficiency, ShipUpgradeId.EmpPulse,
            };
            int[] v2Levels = { 1, 1, 2, 1, 1, 1, 3, 1 };
            for (int i = 0; i < ids.Length; i++)
                Assert((int)ids[i] == i + 1,
                    row + ": persisted id " + (i + 1) + " must still name " + ids[i] + ".");

            foreach ((string save, bool legacy) in new[]
            {
                ("v2;1:1;2:1;3:2;4:1;5:1;6:1;7:3;8:1", false),
                ("1;2;3;4;5;6;7;8", true),
            })
            {
                var loaded = new RefitLedger();
                loaded.ReplaceWith(RefitSaveCodec.Decode(save));
                Assert(loaded.Count == 7 && loaded.LevelOf(ShipUpgradeId.Beacon) == 0,
                    row + ": a pre-Beacon " + (legacy ? "v1" : "v2") + " save must keep seven refits, drop retired id 8 and not grant Beacon.");
                Assert(loaded.LevelOf(ShipUpgradeId.EmpPulse) == 0 && !RefitSaveCodec.Encode(loaded).Contains("8:"),
                    row + ": retired id 8 must load as level 0 and be omitted when the " + (legacy ? "v1" : "v2") + " save is re-encoded.");
                for (int i = 0; i < ids.Length; i++)
                {
                    int expected = ids[i] == ShipUpgradeId.EmpPulse ? 0 : legacy ? 1 : v2Levels[i];
                    Assert(loaded.LevelOf(ids[i]) == expected,
                        row + ": loading " + (legacy ? "v1" : "v2") + " must keep " + ids[i] + " at level " + expected + ".");
                }
            }
        }

        private static void CheckBeaconLevelOneBrightens()
        {
            const string row = nameof(CheckBeaconLevelOneBrightens);
            FakeBeaconRig rig = VanillaRig();
            var presentation = new BeaconPresentation();
            presentation.Attach(rig);
            presentation.Apply(1, true, true, BeaconTuning.Default);
            AssertLamps(rig, 1.5f, 2f, row);
            Assert(rig.LampWrites.Count == rig.LampCount,
                row + ": level 1 must write each lamp exactly once.");

            presentation.Tick(1f, true, true, BeaconTuning.Default);
            Assert(presentation.Yaw == 0f && rig.YawWrites.Count == 0,
                row + ": level 1 must keep the vanilla yaw without writing a rotation.");
            Assert(rig.LampWrites.Count == rig.LampCount,
                row + ": an unchanged level-1 tick must not rewrite the lamps.");
        }

        private static void CheckBeaconLevelTwoSweeps()
        {
            const string row = nameof(CheckBeaconLevelTwoSweeps);
            FakeBeaconRig rig = VanillaRig();
            var presentation = new BeaconPresentation();
            presentation.Attach(rig);
            presentation.Apply(2, true, true, BeaconTuning.Default);
            AssertLamps(rig, 1.5f, 2f, row);
            Assert(rig.YawWrites.Count == 0,
                row + ": applying level 2 must not advance yaw without elapsed time.");

            presentation.Tick(1f, true, true, BeaconTuning.Default);
            AssertYaw(presentation, rig, 72f, row);
            presentation.Tick(.5f, true, true, BeaconTuning.Default);
            AssertYaw(presentation, rig, 108f, row);
            presentation.Tick(4f, true, true, BeaconTuning.Default);
            AssertYaw(presentation, rig, 36f, row);
            Assert(rig.YawWrites.Count == 3,
                row + ": each advancing tick must write its new yaw exactly once.");
            presentation.Tick(0f, true, true, BeaconTuning.Default);
            AssertYaw(presentation, rig, 36f, row);
            Assert(rig.YawWrites.Count == 3 && rig.LampWrites.Count == rig.LampCount,
                row + ": a zero-delta tick must not write yaw or reapply unchanged brightness.");

            FakeBeaconRig stillRig = VanillaRig();
            var still = new BeaconPresentation();
            var zeroRpm = new BeaconTuning(2f, 1.5f, 0f);
            still.Attach(stillRig);
            still.Apply(2, true, true, zeroRpm);
            still.Tick(1f, true, true, zeroRpm);
            Assert(still.Yaw == 0f && stillRig.YawWrites.Count == 0,
                row + ": zero RPM must keep level 2 at the vanilla yaw without rotation writes.");
            AssertLamps(stillRig, 1.5f, 2f, row);
        }

        private static void CheckBeaconLevelZeroRestoresVanilla()
        {
            const string row = nameof(CheckBeaconLevelZeroRestoresVanilla);
            FakeBeaconRig rig = VanillaRig();
            var presentation = new BeaconPresentation();
            presentation.Attach(rig);
            presentation.Apply(1, true, true, BeaconTuning.Default);
            presentation.Apply(1, true, true, BeaconTuning.Default);
            presentation.Apply(1, true, true, BeaconTuning.Default);
            AssertLamps(rig, 1.5f, 2f, row);
            Assert(rig.LampWrites.Count == rig.LampCount,
                row + ": three identical applies must write each lamp once without compounding.");

            presentation.Apply(2, true, true, BeaconTuning.Default);
            presentation.Tick(1f, true, true, BeaconTuning.Default);
            presentation.Apply(0, true, true, BeaconTuning.Default);
            AssertLamps(rig, 1f, 1f, row);
            Assert(presentation.Yaw == 0f && rig.YawWrites.Count == 2 && rig.YawWrites[1] == 0f
                   && presentation.HasLiveRig && presentation.Level == 0,
                row + ": applying level 0 must restore the vanilla pose and values while retaining the live rig.");

            presentation.Apply(2, true, true, BeaconTuning.Default);
            presentation.Tick(.5f, true, true, BeaconTuning.Default);
            int lampWrites = rig.LampWrites.Count;
            int yawWrites = rig.YawWrites.Count;
            presentation.Restore();
            AssertLamps(rig, 1f, 1f, row);
            Assert(rig.LampWrites.Count == lampWrites + rig.LampCount && rig.YawWrites.Count == yawWrites + 1
                   && rig.YawWrites[rig.YawWrites.Count - 1] == 0f,
                row + ": Restore must write each exact baseline and the vanilla yaw.");
            Assert(!presentation.HasLiveRig && presentation.Level == 0 && presentation.Yaw == 0f,
                row + ": Restore must forget the rig and clear the effective level and yaw.");
            lampWrites = rig.LampWrites.Count;
            yawWrites = rig.YawWrites.Count;
            presentation.Restore();
            Assert(rig.LampWrites.Count == lampWrites && rig.YawWrites.Count == yawWrites,
                row + ": a second Restore must not write lamps or yaw.");
        }

        private static void CheckBeaconLightsOffGate()
        {
            CheckGate(lightsOn: false, powerOnline: true, nameof(CheckBeaconLightsOffGate));
        }

        private static void CheckBeaconPowerDownGate()
        {
            CheckGate(lightsOn: true, powerOnline: false, nameof(CheckBeaconPowerDownGate));
        }

        private static void CheckGate(bool lightsOn, bool powerOnline, string row)
        {
            FakeBeaconRig rig = VanillaRig();
            var presentation = new BeaconPresentation();
            presentation.Attach(rig);
            presentation.Apply(2, true, true, BeaconTuning.Default);
            presentation.Tick(1f, true, true, BeaconTuning.Default);
            AssertLamps(rig, 1.5f, 2f, row);
            AssertYaw(presentation, rig, 72f, row);
            int lampWrites = rig.LampWrites.Count;
            int yawWrites = rig.YawWrites.Count;

            presentation.Tick(1f, lightsOn, powerOnline, BeaconTuning.Default);
            AssertLamps(rig, 1f, 1f, row);
            Assert(presentation.Yaw == 0f && rig.YawWrites.Count == yawWrites + 1
                   && rig.YawWrites[rig.YawWrites.Count - 1] == 0f,
                row + ": closing the gate must write the exact vanilla yaw instead of sweeping.");
            Assert(rig.LampWrites.Count == lampWrites + rig.LampCount && presentation.Level == 2,
                row + ": closing the gate must restore each lamp without losing the owned level.");
            lampWrites = rig.LampWrites.Count;
            yawWrites = rig.YawWrites.Count;
            presentation.Tick(2f, lightsOn, powerOnline, BeaconTuning.Default);
            Assert(presentation.Yaw == 0f && rig.YawWrites.Count == yawWrites && rig.LampWrites.Count == lampWrites,
                row + ": further gated ticks must neither sweep nor repeat the vanilla writes.");

            presentation.Tick(1f, true, true, BeaconTuning.Default);
            AssertLamps(rig, 1.5f, 2f, row);
            AssertYaw(presentation, rig, 72f, row);
            Assert(rig.LampWrites.Count == lampWrites + rig.LampCount && rig.YawWrites.Count == yawWrites + 1,
                row + ": reopening the gate must reapply brightness and resume the sweep from zero.");
        }

        private static void CheckBeaconReattachRecaptures()
        {
            const string row = nameof(CheckBeaconReattachRecaptures);
            FakeBeaconRig rigA = VanillaRig();
            var rigB = new FakeBeaconRig((60f, 900f), (55f, 800f), (8f, 2.7f));
            var presentation = new BeaconPresentation();
            presentation.Attach(rigA);
            presentation.Apply(1, true, true, BeaconTuning.Default);
            presentation.Restore();
            AssertLamps(rigA, 1f, 1f, row);
            int lampWrites = rigA.LampWrites.Count;
            int yawWrites = rigA.YawWrites.Count;
            presentation.Attach(rigB);
            presentation.Apply(1, true, true, BeaconTuning.Default);
            presentation.Tick(1f, true, true, BeaconTuning.Default);
            AssertLamps(rigB, 1.5f, 2f, row);
            Assert(rigB.LampWrites.Count == rigB.LampCount
                   && rigA.LampWrites.Count == lampWrites && rigA.YawWrites.Count == yawWrites,
                row + ": a rebuilt rig must use its new baselines without writing the restored old rig.");

            FakeBeaconRig attachedA = VanillaRig();
            var attachedB = new FakeBeaconRig((60f, 900f), (55f, 800f));
            var replacing = new BeaconPresentation();
            replacing.Attach(attachedA);
            replacing.Apply(1, true, true, BeaconTuning.Default);
            replacing.Attach(attachedB);
            AssertLamps(attachedA, 1f, 1f, row);
            Assert(attachedA.LampWrites.Count == 2 * attachedA.LampCount
                   && attachedA.YawWrites.Count == 1 && attachedA.YawWrites[0] == 0f,
                row + ": attaching a different rig without Restore must first restore the old rig's lamps and yaw.");
            Assert(attachedB.LampWrites.Count == 0 && attachedB.YawWrites.Count == 0,
                row + ": attaching the replacement must capture its baselines before any boost writes.");
            lampWrites = attachedA.LampWrites.Count;
            yawWrites = attachedA.YawWrites.Count;
            replacing.Apply(1, true, true, BeaconTuning.Default);
            AssertLamps(attachedB, 1.5f, 2f, row);
            Assert(attachedA.LampWrites.Count == lampWrites && attachedA.YawWrites.Count == yawWrites,
                row + ": applying to the directly replaced rig must leave the old rig untouched.");
        }

        private static void CheckBeaconHiddenPostSkipsWrites()
        {
            const string row = nameof(CheckBeaconHiddenPostSkipsWrites);
            FakeBeaconRig rig = VanillaRig();
            rig.IsShown = false;
            var presentation = new BeaconPresentation();
            presentation.Attach(rig);
            presentation.Apply(2, true, true, BeaconTuning.Default);
            presentation.Tick(1f, true, true, BeaconTuning.Default);
            Assert(rig.LampWrites.Count == 0 && rig.YawWrites.Count == 0 && presentation.Yaw == 0f,
                row + ": a hidden light post must receive no lamp or yaw writes and must not advance its sweep.");

            rig.IsShown = true;
            presentation.Tick(1f, true, true, BeaconTuning.Default);
            AssertLamps(rig, 1.5f, 2f, row);
            AssertYaw(presentation, rig, 72f, row);
            Assert(rig.LampWrites.Count == rig.LampCount && rig.YawWrites.Count == 1,
                row + ": showing the post must apply its pending brightness and start sweeping from zero.");
        }

        private static void CheckBeaconPartialLossRestoresSurvivors()
        {
            const string row = nameof(CheckBeaconPartialLossRestoresSurvivors);
            foreach (bool loseMovingMember in new[] { false, true })
            foreach (bool restoreOnTick in new[] { false, true })
            {
                string scenario = (loseMovingMember ? "moving-member loss" : "lamp loss")
                    + (restoreOnTick ? " on Tick" : " on Restore");
                var rig = new FakeBeaconRig((44f, 762.07f), (44f, 762.07f));
                var presentation = new BeaconPresentation();
                presentation.Attach(rig);
                presentation.Apply(2, true, true, BeaconTuning.Default);
                presentation.Tick(1f, true, true, BeaconTuning.Default);
                Assert(rig.GetRange(0) == 66f && rig.GetIntensity(0) == 1524.14f
                       && presentation.Yaw != 0f && rig.YawWrites[rig.YawWrites.Count - 1] != 0f,
                    row + ": " + scenario + " must start with a boosted, sweeping rig.");
                int lampWrites = rig.LampWrites.Count;
                int yawWrites = rig.YawWrites.Count;
                if (loseMovingMember)
                    rig.DestroyedMoving[2] = true;
                else
                    rig.DestroyedLamps[1] = true;

                if (restoreOnTick)
                    presentation.Tick(1f, true, true, BeaconTuning.Default);
                else
                    presentation.Restore(); // BeaconEffect.Apply(0) uses Restore.

                int survivors = loseMovingMember ? 2 : 1;
                Assert(rig.LampWrites.Count == lampWrites + survivors,
                    row + ": " + scenario + " must write only surviving lamps once.");
                for (int i = 0; i < survivors; i++)
                {
                    Assert(rig.LampWrites[lampWrites + i] == (i, 44f, 762.07f)
                           && rig.GetRange(i) == 44f && rig.GetIntensity(i) == 762.07f,
                        row + ": " + scenario + " must restore lamp " + i + " to exactly 44 / 762.07.");
                }
                Assert(rig.YawWrites.Count == yawWrites + 1 && rig.YawWrites[rig.YawWrites.Count - 1] == 0f,
                    row + ": " + scenario + " must write the exact vanilla yaw.");
                Assert(!presentation.HasLiveRig && presentation.Level == 0 && presentation.Yaw == 0f,
                    row + ": " + scenario + " must detach the invalid rig and clear its level and yaw.");
                lampWrites = rig.LampWrites.Count;
                yawWrites = rig.YawWrites.Count;
                presentation.Tick(1f, true, true, BeaconTuning.Default);
                presentation.Restore();
                Assert(rig.LampWrites.Count == lampWrites && rig.YawWrites.Count == yawWrites,
                    row + ": " + scenario + " must leave no attached rig for later ticks or restores to write.");

                var replacement = new FakeBeaconRig((rig.GetRange(0), rig.GetIntensity(0)), (44f, 762.07f));
                presentation.Attach(replacement);
                presentation.Apply(1, true, true, BeaconTuning.Default);
                Assert(replacement.LampWrites.Count == 2 && replacement.LampWrites[0] == (0, 66f, 1524.14f)
                       && replacement.GetRange(0) == 66f && replacement.GetIntensity(0) == 1524.14f,
                    row + ": " + scenario + " must recapture 44 / 762.07 and apply level 1 without compounding.");
                presentation.Restore();
                Assert(replacement.GetRange(0) == 44f && replacement.GetIntensity(0) == 762.07f,
                    row + ": " + scenario + " must retain exactly 44 / 762.07 as the replacement baseline.");
            }
        }

        private static FakeBeaconRig VanillaRig()
        {
            return new FakeBeaconRig((44f, 762.07f), (44f, 762.07f), (10f, 3.3f));
        }

        private static void AssertLamps(FakeBeaconRig rig, float rangeMultiplier, float intensityMultiplier, string row)
        {
            for (int i = 0; i < rig.LampCount; i++)
            {
                float range = rangeMultiplier == 1f ? rig.Baselines[i].Range : rig.Baselines[i].Range * rangeMultiplier;
                float intensity = intensityMultiplier == 1f ? rig.Baselines[i].Intensity : rig.Baselines[i].Intensity * intensityMultiplier;
                Assert(rig.GetRange(i) == range && rig.GetIntensity(i) == intensity,
                    row + ": lamp " + i + " must have exact baseline-derived range " + range + " and intensity " + intensity
                    + ", not " + rig.GetRange(i) + " and " + rig.GetIntensity(i) + ".");
            }
        }

        private static void AssertYaw(BeaconPresentation presentation, FakeBeaconRig rig, float expected, string row)
        {
            Assert(Math.Abs(presentation.Yaw - expected) <= .001f && rig.YawWrites.Count > 0
                   && Math.Abs(rig.YawWrites[rig.YawWrites.Count - 1] - expected) <= .001f,
                row + ": the sweep and last written yaw must be " + expected + " degrees.");
        }

        private sealed class FakeBeaconRig : IBeaconRig
        {
            internal readonly (float Range, float Intensity)[] Baselines;
            internal readonly List<(int Lamp, float Range, float Intensity)> LampWrites = new List<(int, float, float)>();
            internal readonly List<float> YawWrites = new List<float>();
            internal readonly bool[] DestroyedLamps;
            internal readonly bool[] DestroyedMoving;
            private readonly (float Range, float Intensity)[] _lamps;

            internal FakeBeaconRig(params (float Range, float Intensity)[] baselines)
            {
                Baselines = ((float Range, float Intensity)[])baselines.Clone();
                _lamps = ((float Range, float Intensity)[])baselines.Clone();
                DestroyedLamps = new bool[baselines.Length];
                DestroyedMoving = new bool[baselines.Length + 1];
            }

            public bool IsValid => Array.IndexOf(DestroyedLamps, true) < 0 && Array.IndexOf(DestroyedMoving, true) < 0;
            public bool IsShown { get; set; } = true;
            public int LampCount => _lamps.Length;
            public float GetRange(int lamp) => _lamps[lamp].Range;
            public float GetIntensity(int lamp) => _lamps[lamp].Intensity;

            public void SetLamp(int lamp, float range, float intensity)
            {
                if (DestroyedLamps[lamp])
                    return;
                LampWrites.Add((lamp, range, intensity));
                _lamps[lamp] = (range, intensity);
            }

            public void SetYaw(float degrees)
            {
                for (int i = 0; i < DestroyedMoving.Length; i++)
                {
                    if (DestroyedMoving[i])
                        continue;
                    YawWrites.Add(degrees);
                    return;
                }
            }
        }
    }
}
