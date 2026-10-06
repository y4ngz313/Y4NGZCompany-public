using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Facility.Interior;
using Y4NGZCompany.Facility.Interior.Placement;

namespace InteriorTileRoomClassifierChecks
{
    /// <summary>
    /// Headless regression for #686: tile identity decides room-versus-transit, and Engine A's
    /// gates rank instead of reject. The tile list is the vanilla Level1Flow dungeon from the
    /// Test 3 run of 2026-09-03 (52 tiles, `[MoonContracts.ShadowRaid] Candidate` lines), on
    /// which the shipped code rejected every real room and put the container, the mainframe,
    /// and the company stash in corridor junctions.
    /// </summary>
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        /// <summary>One tile as the Engine A scan measured it (values copied from the log).</summary>
        private sealed class LoggedTile
        {
            internal string Name;
            internal float SizeX;
            internal float SizeZ;
            internal float Area;
            internal int Doorways;
            internal float Depth;
            internal float Branch;
            internal float Path;
            internal float Horizontal;
            internal bool MainPath;
            internal bool NavMesh = true;
            internal bool Reachable = true;

            internal Bounds Bounds => new Bounds(Vector3.zero, new Vector3(SizeX, 5.5f, SizeZ));
        }

        private static LoggedTile T(
            string name, float sizeX, float sizeZ, int doorways,
            float depth, float branch, float path, float horizontal, bool mainPath,
            bool navMesh = true, bool reachable = true)
        {
            return new LoggedTile
            {
                Name = name, SizeX = sizeX, SizeZ = sizeZ, Area = sizeX * sizeZ, Doorways = doorways,
                Depth = depth, Branch = branch, Path = path, Horizontal = horizontal, MainPath = mainPath,
                NavMesh = navMesh, Reachable = reachable,
            };
        }

        // Every distinct candidate line from the 2026-09-03 run, with the AABB sizes reconstructed
        // from the logged areas (junctions are 9.46 x 9.50; rooms are square-ish unless the
        // TileAudit line said otherwise). Repeated junction instances are listed once per distinct
        // metric set so the replay ranks the same population the game did.
        private static List<LoggedTile> Level1FlowTest3()
        {
            return new List<LoggedTile>
            {
                // Real rooms — all rejected by the shipped gates.
                T("LargeForkTileB(Clone)", 40.2f, 40.1f, 7, 0.53f, 0.00f, 84.9f, 41.7f, true),
                T("SmallPillarRoom(Clone)", 13.4f, 13.5f, 3, 0.60f, 0.00f, 89.8f, 54.5f, true),
                T("4x4ServerRoomTile(Clone)", 18.9f, 18.9f, 2, 0.67f, 0.00f, 82.2f, 35.0f, true),
                T("SmallStorageTile(Clone)", 19.0f, 19.0f, 1, 1.00f, 0.00f, 20.8f, 16.9f, true),
                T("SmallRoom2(Clone)", 13.1f, 13.1f, 1, 0.73f, 0.00f, 77.6f, 32.2f, false),
                T("SmallLRoom(Clone)", 19.0f, 19.0f, 1, 0.13f, 1.00f, 37.9f, 37.4f, false),
                T("DoubleDoorRoom(Clone)", 27.0f, 26.9f, 1, 0.20f, 1.00f, 61.3f, 52.1f, false),

                // The survivors: square corridor junctions.
                T("HallwayCloverIntersection(Clone)", 9.49f, 9.49f, 1, 0.60f, 0.00f, 91.3f, 53.7f, false),
                T("HallwayCloverIntersection(Clone)", 9.49f, 9.49f, 1, 0.53f, 0.00f, 134.8f, 62.3f, false),
                T("HallwayCloverIntersection(Clone)", 9.49f, 9.49f, 1, 0.47f, 0.67f, 107.5f, 49.3f, false),
                T("HallwayCloverIntersection(Clone)", 9.49f, 9.49f, 4, 0.80f, 0.00f, 78.9f, 18.2f, true),
                T("HallwayCloverInverse(Clone)", 9.49f, 9.49f, 1, 0.53f, 0.67f, 155.8f, 63.3f, false),
                T("HallwayCloverInverse(Clone)", 9.49f, 9.49f, 1, 0.93f, 0.50f, 33.9f, 16.1f, false),
                T("HallwayCloverInverse(Clone)", 9.49f, 9.49f, 3, 0.53f, 0.00f, 96.2f, 57.3f, false),
                T("THallwayIntersectionB(Clone)", 9.46f, 9.50f, 1, 0.53f, 0.33f, 105.7f, 46.4f, false),
                T("THallwayIntersectionB(Clone)", 9.46f, 9.50f, 4, 0.40f, 0.00f, 56.4f, 24.3f, true),
                T("THallwayIntersectionB(Clone)", 9.46f, 9.50f, 1, 0.87f, 0.50f, 33.0f, 34.6f, false, reachable: false),
                T("THallwayIntersectionB(Clone)", 9.46f, 9.50f, 4, 0.33f, 0.00f, 46.9f, 19.8f, true, navMesh: false),

                // Other transit tiles.
                T("NarrowHallwayTile(Clone)", 13.5f, 20.1f, 4, 0.47f, 0.00f, 72.4f, 41.0f, true),
                T("SmallStairTile(Clone)", 10.8f, 10.8f, 2, 0.53f, 0.33f, 146.3f, 65.3f, false, navMesh: false),
                T("4x4BigStairTile(Clone)", 19.1f, 19.0f, 1, 0.07f, 1.00f, 29.8f, 19.4f, false),
                T("CatwalkTile2x1(Clone)", 8.8f, 17.4f, 3, 0.87f, 0.00f, 32.4f, 10.9f, true, navMesh: false),
                T("Diagonal1Tile(Clone)", 19.0f, 19.0f, 2, 0.53f, 0.00f, 129.6f, 66.7f, false, navMesh: false),
                T("ElevatorConnector(Clone)", 4.0f, 9.0f, 1, 0.00f, 0.00f, 0.9f, 0.9f, true),
                T("StartRoom(Clone)", 9.5f, 9.5f, 4, 0.07f, 0.00f, 61.2f, 3.9f, true, navMesh: false),
            };
        }

        private static int Main()
        {
            Run("vanilla Level1Flow rooms classify as rooms", VanillaRoomsAreRooms);
            Run("vanilla Level1Flow junctions classify as junctions", VanillaJunctionsAreJunctions);
            Run("vanilla Level1Flow stairs, catwalks, connectors, and diagonals are transit", VanillaTransitTilesAreTransit);
            Run("start room is the entrance, not a room", StartRoomIsEntrance);
            Run("mineshaft Level3Flow tiles are transit", MineshaftTilesAreTransit);
            Run("modded interior names follow the same vocabulary", ModdedNamesFollowVocabulary);
            Run("hallway beats hall, so GrandHall stays a room", HallwayBeatsHall);
            Run("identity is independent of the shape tier", IdentityIgnoresShapeTier);
            Run("tile set name decides when the tile name says nothing", TileSetNameDecides);
            Run("archetype name decides when name and tile set say nothing", ArchetypeNameDecides);
            Run("shape fallback: thin corridor is a hallway", ShapeFallbackThinCorridor);
            Run("shape fallback: small three-door square is a junction", ShapeFallbackSmallJunction);
            Run("shape fallback: large square with no identity is a room", ShapeFallbackLargeSquareRoom);
            Run("shape fallback: relaxed tier accepts what strict rejects", ShapeFallbackRelaxedTier);
            Run("AnyRoom reports rooms in a mixed list", AnyRoomMixedList);

            Run("Engine A replay: Shadow Raid picks a real room on the Test 3 layout", ReplayShadowRaidPicksRoom);
            Run("Engine A replay: every junction ranks below every room", ReplayJunctionsRankBelowRooms);
            Run("Engine A replay: Generic profile picks a room that passes every gate", ReplayGenericPicksStrictRoom);
            Run("Engine A: hard gates still reject", HardGatesStillReject);
            Run("Engine A: a room that passes every gate outranks a higher-scoring room that missed one", StrictRoomBeatsRelaxedRoom);
            Run("Engine A: closest-to-passing room ranks first inside the relaxed tier", RelaxedTierRanksByShortfall);
            Run("Engine A: transit tiles are selectable only when no room is", TransitOnlyWhenNoRoom);
            Run("Engine A: tier ladder ordering is stable", TierLadderOrdering);
            Run("Mainframe: strict admits one used doorway, not two", MainframeStrictDeadEnd);
            Run("Mainframe: safe room tiers retain area and transit boundaries", MainframeSafeRoomBoundaries);

            if (_failed == 0)
            {
                Console.WriteLine($"Interior tile room classifier checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Interior tile room classifier checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ---------------------------------------------------------------- classifier

        private static TileRoomVerdict Classify(LoggedTile tile, bool strict = true)
        {
            return TileRoomClassifier.Classify(tile.Name, null, null, tile.Bounds, tile.Area, tile.Doorways, strict);
        }

        private static TileRoomVerdict Classify(string name, float sizeX = 10f, float sizeZ = 10f, int doorways = 1, string tileSet = null, string archetype = null, bool strict = true)
        {
            return TileRoomClassifier.Classify(name, tileSet, archetype, new Bounds(Vector3.zero, new Vector3(sizeX, 5f, sizeZ)), sizeX * sizeZ, doorways, strict);
        }

        private static void VanillaRoomsAreRooms()
        {
            string[] rooms = { "4x4ServerRoomTile(Clone)", "SmallStorageTile(Clone)", "SmallRoom2(Clone)", "SmallPillarRoom(Clone)", "SmallLRoom(Clone)", "DoubleDoorRoom(Clone)" };
            foreach (string name in rooms)
            {
                TileRoomVerdict verdict = Classify(name);
                Assert(verdict.IsRoom && verdict.Source == TileRoomVerdictSource.Name, $"{name} read as {verdict}.");
            }

            // No token in its name; a 40 x 40 m, seven-door hall falls to the bounds rule and reads as a room.
            TileRoomVerdict fork = Classify("LargeForkTileB(Clone)", 40.2f, 40.1f, 7);
            Assert(fork.IsRoom && fork.Source == TileRoomVerdictSource.Shape, $"LargeForkTileB read as {fork}.");
        }

        private static void VanillaJunctionsAreJunctions()
        {
            foreach (string name in new[] { "HallwayCloverIntersection(Clone)", "HallwayCloverInverse(Clone)", "THallwayIntersectionB(Clone)" })
            {
                for (int doorways = 1; doorways <= 4; doorways++)
                {
                    TileRoomVerdict verdict = Classify(name, 9.46f, 9.50f, doorways);
                    Assert(!verdict.IsRoom, $"{name} with {doorways} doorway(s) read as {verdict}.");
                    Assert(verdict.Kind == TileRoomKind.Junction, $"{name} read as {verdict.Kind}, expected Junction.");
                    Assert(verdict.Source == TileRoomVerdictSource.Name, $"{name} was decided by {verdict.Source}, not its name.");
                }
            }

            // The same square AABB with no name is exactly the blind spot the shape rule has.
            TileRoomVerdict blind = Classify("Tile22", 9.46f, 9.50f, 1);
            Assert(blind.IsRoom && blind.Source == TileRoomVerdictSource.Shape, "A nameless 9.5 m square should still fall to the shape rule (documenting the blind spot).");
        }

        private static void VanillaTransitTilesAreTransit()
        {
            var expected = new Dictionary<string, TileRoomKind>
            {
                { "NarrowHallwayTile(Clone)", TileRoomKind.Hallway },
                { "SmallStairTile(Clone)", TileRoomKind.Stair },
                { "4x4BigStairTile(Clone)", TileRoomKind.Stair },
                { "CatwalkTile2x1(Clone)", TileRoomKind.Catwalk },
                { "CatwalkTile2x1Split(Clone)", TileRoomKind.Catwalk },
                { "ElevatorConnector(Clone)", TileRoomKind.Stair },
                { "Diagonal1Tile(Clone)", TileRoomKind.Connector },
            };
            foreach (KeyValuePair<string, TileRoomKind> pair in expected)
            {
                TileRoomVerdict verdict = Classify(pair.Key, 19f, 19f, 2);
                Assert(verdict.Kind == pair.Value, $"{pair.Key} read as {verdict}, expected {pair.Value}.");
                Assert(verdict.IsTransit, $"{pair.Key} is not transit.");
            }
        }

        private static void StartRoomIsEntrance()
        {
            TileRoomVerdict verdict = Classify("StartRoom(Clone)", 9.5f, 9.5f, 4);
            Assert(verdict.Kind == TileRoomKind.Entrance, $"StartRoom read as {verdict}.");
            Assert(!verdict.IsRoom && !verdict.IsTransit, "Entrance must be neither room nor transit.");
            Assert(Classify("ManorStartRoom(Clone)").Kind == TileRoomKind.Entrance, "ManorStartRoom should be the entrance.");
            Assert(Classify("MineshaftStartTile(Clone)").Kind == TileRoomKind.Entrance, "MineshaftStartTile should be the entrance.");
        }

        private static void MineshaftTilesAreTransit()
        {
            Assert(Classify("CaveCrampedIntersectTile(Clone)", 8f, 8f, 3).Kind == TileRoomKind.Junction, "CaveCrampedIntersectTile should be a junction.");
            Assert(Classify("CaveForkStairTile(Clone)").Kind == TileRoomKind.Stair, "CaveForkStairTile should be a stair.");
            Assert(Classify("CaveLongRampTile(Clone)").Kind == TileRoomKind.Stair, "CaveLongRampTile should be a ramp/stair.");
            Assert(Classify("CaveEntranceTile1x1(Clone)").Kind == TileRoomKind.Entrance, "CaveEntranceTile1x1 should be the entrance.");
            Assert(Classify("CaveCramped ExitTile Variant(Clone)").Kind == TileRoomKind.Entrance, "CaveCramped ExitTile Variant should be an entrance/exit.");
        }

        private static void ModdedNamesFollowVocabulary()
        {
            Assert(Classify("SmallRegCitSleepingChamber(Clone)").IsRoom, "SleepingChamber should be a room.");
            Assert(Classify("MediumRoomHallway1B(Clone)").Kind == TileRoomKind.Hallway, "MediumRoomHallway1B should be a hallway (transit vocabulary wins).");
            Assert(Classify("LargerTunnel(Clone)").Kind == TileRoomKind.Hallway, "LargerTunnel should be a hallway.");
            Assert(Classify("CloverTile(Clone)").Kind == TileRoomKind.Junction, "CloverTile should be a junction.");
            Assert(Classify("LibraryRoom(Clone)").IsRoom, "LibraryRoom should be a room.");
            Assert(Classify("KitchenTile(Clone)").IsRoom, "KitchenTile should be a room.");
        }

        private static void HallwayBeatsHall()
        {
            Assert(Classify("GrandHall(Clone)").IsRoom, "GrandHall should be a room.");
            Assert(Classify("MainHallTile(Clone)").IsRoom, "MainHallTile should be a room.");
            Assert(Classify("HallwayA(Clone)").Kind == TileRoomKind.Hallway, "HallwayA should be a hallway.");
        }

        private static void IdentityIgnoresShapeTier()
        {
            TileRoomVerdict strict = Classify("THallwayIntersectionB(Clone)", 9.46f, 9.5f, 1, strict: true);
            TileRoomVerdict relaxed = Classify("THallwayIntersectionB(Clone)", 9.46f, 9.5f, 1, strict: false);
            Assert(strict.Kind == relaxed.Kind && strict.Source == relaxed.Source, "Identity verdicts must not depend on the shape tier.");
        }

        private static void TileSetNameDecides()
        {
            TileRoomVerdict verdict = Classify("TileA(Clone)", 9.5f, 9.5f, 1, tileSet: "Level1Hallways");
            Assert(verdict.Kind == TileRoomKind.Hallway && verdict.Source == TileRoomVerdictSource.TileSet, $"Tile set fallback read {verdict}.");
            TileRoomVerdict room = Classify("TileB(Clone)", 9.5f, 9.5f, 1, tileSet: "Level1Rooms");
            Assert(room.IsRoom && room.Source == TileRoomVerdictSource.TileSet, $"Tile set fallback read {room}.");
        }

        private static void ArchetypeNameDecides()
        {
            TileRoomVerdict verdict = Classify("TileC(Clone)", 9.5f, 9.5f, 1, tileSet: "SetC", archetype: "CorridorArchetype");
            Assert(verdict.Kind == TileRoomKind.Hallway && verdict.Source == TileRoomVerdictSource.Archetype, $"Archetype fallback read {verdict}.");
        }

        private static void ShapeFallbackThinCorridor()
        {
            TileRoomVerdict verdict = Classify("TileD(Clone)", 3.0f, 20f, 2);
            Assert(verdict.Kind == TileRoomKind.Hallway && verdict.Source == TileRoomVerdictSource.Shape, $"Thin corridor read {verdict}.");
        }

        private static void ShapeFallbackSmallJunction()
        {
            TileRoomVerdict verdict = Classify("TileE(Clone)", 8f, 8f, 3);
            Assert(verdict.Kind == TileRoomKind.Junction && verdict.Token == "doorway-junction", $"Small three-door square read {verdict}.");
        }

        private static void ShapeFallbackLargeSquareRoom()
        {
            TileRoomVerdict verdict = Classify("TileF(Clone)", 18f, 18f, 3);
            Assert(verdict.IsRoom && verdict.Source == TileRoomVerdictSource.Shape, $"Large square read {verdict}.");
        }

        private static void ShapeFallbackRelaxedTier()
        {
            // 3.0 m wide: below the strict 3.5 m minimum span, above the relaxed 2.5 m one; a short
            // piece with area under the aspect cut still passes the aspect test at 4:1 relaxed.
            TileRoomVerdict strict = Classify("TileG(Clone)", 3.0f, 12f, 2, strict: true);
            TileRoomVerdict relaxed = Classify("TileG(Clone)", 3.0f, 12f, 2, strict: false);
            Assert(!strict.IsRoom, $"Strict tier should reject a 3 m span: {strict}.");
            Assert(relaxed.IsRoom, $"Relaxed tier should accept a 3 m span at 4:1: {relaxed}.");
        }

        private static void AnyRoomMixedList()
        {
            var verdicts = new List<TileRoomVerdict>
            {
                Classify("HallwayA(Clone)"),
                Classify("SmallRoom2(Clone)"),
            };
            Assert(TileRoomClassifier.AnyRoom(verdicts), "AnyRoom missed the room.");
            verdicts.RemoveAt(1);
            Assert(!TileRoomClassifier.AnyRoom(verdicts), "AnyRoom reported a room in a transit-only list.");
            Assert(!TileRoomClassifier.AnyRoom(null), "AnyRoom(null) must be false.");
        }

        // ---------------------------------------------------------------- Engine A replay

        private sealed class Ranked
        {
            internal LoggedTile Tile;
            internal InteriorCandidateMetrics Metrics;
            internal InteriorCandidateVerdict Verdict;
        }

        private static List<Ranked> Rank(InteriorSelectionProfile profile, List<LoggedTile> tiles)
        {
            InteriorCandidateRules rules = InteriorCandidateRules.Create(profile);
            var ranked = new List<Ranked>(tiles.Count);
            foreach (LoggedTile tile in tiles)
            {
                var metrics = new InteriorCandidateMetrics(
                    tile.Area,
                    Classify(tile),
                    tile.NavMesh,
                    tile.Reachable,
                    tile.Depth,
                    tile.Branch,
                    tile.Path,
                    tile.Horizontal,
                    tile.Doorways,
                    tile.MainPath);
                ranked.Add(new Ranked { Tile = tile, Metrics = metrics, Verdict = InteriorCandidateGates.Evaluate(profile, rules, metrics) });
            }

            ranked.Sort((a, b) => InteriorCandidateGates.Compare(a.Verdict, a.Metrics, a.Tile.Name, b.Verdict, b.Metrics, b.Tile.Name));
            return ranked;
        }

        private static void ReplayShadowRaidPicksRoom()
        {
            List<Ranked> ranked = Rank(InteriorSelectionProfile.ShadowRaid, Level1FlowTest3());
            Ranked best = ranked[0];
            Assert(best.Verdict.Selectable, "Best candidate must be selectable.");
            Assert(best.Metrics.RoomVerdict.IsRoom, $"Shadow Raid picked '{best.Tile.Name}' ({best.Metrics.RoomVerdict}), not a room.");
            Assert(best.Tile.Name != "HallwayCloverIntersection(Clone)", "The shipped pick (a clover junction) must no longer win.");

            // Nothing on this layout passes every Shadow Raid gate (that is the whole bug), so the
            // winner comes from the ranked room tier — and it is the deepest leaf room the layout has.
            Assert(best.Verdict.Tier == InteriorCandidateTier.RoomRelaxed, $"Expected the ranked room tier, got {best.Verdict.Tier} ({best.Verdict.Reason}).");
            Assert(best.Tile.Name == "DoubleDoorRoom(Clone)", $"Expected DoubleDoorRoom to rank first, got '{best.Tile.Name}' (rank {best.Verdict.RankScore:0.0}).");
        }

        private static void ReplayJunctionsRankBelowRooms()
        {
            List<Ranked> ranked = Rank(InteriorSelectionProfile.ShadowRaid, Level1FlowTest3());
            int lastRoomIndex = -1;
            int firstTransitIndex = int.MaxValue;
            for (int i = 0; i < ranked.Count; i++)
            {
                if (!ranked[i].Verdict.Selectable)
                    continue;
                if (ranked[i].Metrics.RoomVerdict.IsRoom)
                    lastRoomIndex = Math.Max(lastRoomIndex, i);
                else
                    firstTransitIndex = Math.Min(firstTransitIndex, i);
            }

            Assert(lastRoomIndex >= 0, "No selectable room in the replay.");
            Assert(firstTransitIndex != int.MaxValue, "No selectable transit tile in the replay (expected some as the last resort).");
            Assert(lastRoomIndex < firstTransitIndex, $"A transit tile ranked at {firstTransitIndex} ahead of a room at {lastRoomIndex}.");
        }

        private static void ReplayGenericPicksStrictRoom()
        {
            List<Ranked> ranked = Rank(InteriorSelectionProfile.Generic, Level1FlowTest3());
            Ranked best = ranked[0];
            Assert(best.Metrics.RoomVerdict.IsRoom, $"Generic picked '{best.Tile.Name}', not a room.");
            Assert(best.Verdict.Tier == InteriorCandidateTier.RoomStrict, $"Generic should find a room that passes every gate; got {best.Verdict.Tier} for '{best.Tile.Name}' ({best.Verdict.Reason}).");
        }

        private static void HardGatesStillReject()
        {
            InteriorCandidateRules rules = InteriorCandidateRules.Create(InteriorSelectionProfile.Generic);
            TileRoomVerdict room = Classify("SmallRoom2(Clone)");

            var tiny = new InteriorCandidateMetrics(10f, room, true, true, 0.8f, 0.5f, 80f, 40f, 1, false);
            Assert(InteriorCandidateGates.Evaluate(InteriorSelectionProfile.Generic, rules, tiny).Tier == InteriorCandidateTier.Rejected, "Undersized tile must be rejected.");

            var noNav = new InteriorCandidateMetrics(200f, room, false, true, 0.8f, 0.5f, 80f, 40f, 1, false);
            Assert(InteriorCandidateGates.Evaluate(InteriorSelectionProfile.Generic, rules, noNav).Tier == InteriorCandidateTier.Rejected, "Tile without NavMesh must be rejected.");

            var sealedTile = new InteriorCandidateMetrics(200f, room, true, false, 0.8f, 0.5f, 80f, 40f, 1, false);
            InteriorCandidateVerdict verdict = InteriorCandidateGates.Evaluate(InteriorSelectionProfile.Generic, rules, sealedTile);
            Assert(verdict.Tier == InteriorCandidateTier.Rejected && !verdict.Selectable, "Unreachable tile must be rejected.");
            Assert(verdict.Reason.Contains("unreachable"), $"Reason should say unreachable: {verdict.Reason}");
        }

        private static void StrictRoomBeatsRelaxedRoom()
        {
            InteriorCandidateRules rules = InteriorCandidateRules.Create(InteriorSelectionProfile.ShadowRaid);
            TileRoomVerdict room = Classify("SmallRoom2(Clone)");

            // Passes every Shadow Raid gate with a modest score.
            var modest = new InteriorCandidateMetrics(120f, room, true, true, 0.60f, 0.40f, 100f, 50f, 1, false);
            // Much deeper and larger (higher raw score) but 3 m short of the path gate.
            var deep = new InteriorCandidateMetrics(700f, room, true, true, 0.95f, 1.00f, 92f, 40f, 1, false);

            InteriorCandidateVerdict modestVerdict = InteriorCandidateGates.Evaluate(InteriorSelectionProfile.ShadowRaid, rules, modest);
            InteriorCandidateVerdict deepVerdict = InteriorCandidateGates.Evaluate(InteriorSelectionProfile.ShadowRaid, rules, deep);
            Assert(modestVerdict.Tier == InteriorCandidateTier.RoomStrict, $"Modest room should pass every gate: {modestVerdict.Reason}");
            Assert(deepVerdict.Tier == InteriorCandidateTier.RoomRelaxed, $"Deep room should sit in the relaxed tier: {deepVerdict.Reason}");
            Assert(deepVerdict.Score > modestVerdict.Score, "Test premise: the deep room needs the higher raw score.");
            Assert(InteriorCandidateGates.Compare(modestVerdict, modest, "modest", deepVerdict, deep, "deep") < 0, "The room that passed every gate must rank first.");
        }

        private static void RelaxedTierRanksByShortfall()
        {
            InteriorCandidateRules rules = InteriorCandidateRules.Create(InteriorSelectionProfile.ShadowRaid);
            TileRoomVerdict room = Classify("SmallRoom2(Clone)");

            // Same raw geometry except depth: one misses the 0.55 depth gate by 0.02, the other by 0.40.
            var nearMiss = new InteriorCandidateMetrics(300f, room, true, true, 0.53f, 0.00f, 100f, 50f, 1, false);
            var farMiss = new InteriorCandidateMetrics(300f, room, true, true, 0.15f, 0.00f, 100f, 50f, 1, false);
            InteriorCandidateVerdict near = InteriorCandidateGates.Evaluate(InteriorSelectionProfile.ShadowRaid, rules, nearMiss);
            InteriorCandidateVerdict far = InteriorCandidateGates.Evaluate(InteriorSelectionProfile.ShadowRaid, rules, farMiss);
            Assert(near.Tier == InteriorCandidateTier.RoomRelaxed && far.Tier == InteriorCandidateTier.RoomRelaxed, "Both should be relaxed rooms.");
            Assert(near.SoftShortfall < far.SoftShortfall, "Shortfall should grow with the miss.");
            Assert(InteriorCandidateGates.Compare(near, nearMiss, "near", far, farMiss, "far") < 0, "The near miss must rank first.");
        }

        private static void TransitOnlyWhenNoRoom()
        {
            var transitOnly = new List<LoggedTile>
            {
                T("CaveCrampedIntersectTile(Clone)", 8f, 8f, 3, 0.70f, 0.30f, 90f, 40f, false),
                T("CaveLongRampTile(Clone)", 6f, 18f, 2, 0.40f, 0.00f, 60f, 30f, true),
            };
            List<Ranked> ranked = Rank(InteriorSelectionProfile.Generic, transitOnly);
            Assert(ranked[0].Verdict.Selectable, "A transit tile must remain selectable when the interior has no rooms.");
            Assert(ranked[0].Verdict.Tier == InteriorCandidateTier.TransitStrict, $"Expected TransitStrict, got {ranked[0].Verdict.Tier}.");
            Assert(ranked[0].Tile.Name == "CaveCrampedIntersectTile(Clone)", $"Deeper junction should win: got {ranked[0].Tile.Name}.");

            // Add one room that misses a gate: it must now outrank both transit tiles.
            transitOnly.Add(T("CaveRoomTile(Clone)", 12f, 12f, 1, 0.10f, 0.00f, 10f, 5f, true));
            ranked = Rank(InteriorSelectionProfile.Generic, transitOnly);
            Assert(ranked[0].Tile.Name == "CaveRoomTile(Clone)", $"A relaxed room must beat strict transit; got {ranked[0].Tile.Name} ({ranked[0].Verdict.Tier}).");
        }

        private static void TierLadderOrdering()
        {
            Assert((int)InteriorCandidateTier.RoomStrict < (int)InteriorCandidateTier.RoomRelaxed, "RoomStrict must precede RoomRelaxed.");
            Assert((int)InteriorCandidateTier.RoomRelaxed < (int)InteriorCandidateTier.TransitStrict, "RoomRelaxed must precede TransitStrict.");
            Assert((int)InteriorCandidateTier.TransitStrict < (int)InteriorCandidateTier.TransitRelaxed, "TransitStrict must precede TransitRelaxed.");
            Assert((int)InteriorCandidateTier.TransitRelaxed < (int)InteriorCandidateTier.Rejected, "Rejected must be last.");
        }

        private static void MainframeStrictDeadEnd()
        {
            var oneDoor = T("SyntheticRoom", 10f, 5f, 1, 0.5f, 0f, 60f, 50f, false);
            var twoDoors = T("SyntheticRoom", 10f, 5f, 2, 0.5f, 0f, 60f, 50f, false);
            Assert(MainframePlacementPolicy.RoomRejection(oneDoor.Area, Classify(oneDoor).IsRoom,
                oneDoor.Doorways, MainframePlacementPolicy.Strict) == null,
                "mainframe strict rejected the 50m2 one-door room");
            Assert(MainframePlacementPolicy.RoomRejection(twoDoors.Area, Classify(twoDoors).IsRoom,
                twoDoors.Doorways, MainframePlacementPolicy.Strict) == "tile-not-dead-end",
                "mainframe strict admitted the two-door room");
            Assert(MainframePlacementPolicy.RoomRejection(twoDoors.Area, Classify(twoDoors).IsRoom,
                twoDoors.Doorways, MainframePlacementPolicy.RelaxedRoom) == null,
                "mainframe relaxed-1 rejected the 50m2 two-door room");
            Assert(MainframePlacementPolicy.RoomRejection(50f, true, 0, MainframePlacementPolicy.Strict) == "tile-not-dead-end",
                "mainframe strict treated a sealed room as a dead end");
        }

        private static void MainframeSafeRoomBoundaries()
        {
            foreach (string tier in new[] { MainframePlacementPolicy.Strict, MainframePlacementPolicy.RelaxedRoom,
                MainframePlacementPolicy.RelaxedSmallRoom })
            {
                var hallway = T("NarrowHallwayTile", 10f, 10f, 1, 0.5f, 0f, 60f, 50f, false);
                Assert(MainframePlacementPolicy.RoomRejection(hallway.Area, Classify(hallway).IsRoom, 1, tier) == "tile-not-room",
                    tier + " admitted a hallway into a safe tier");
            }
            Assert(MainframePlacementPolicy.RoomRejection(49.99f, true, 1, MainframePlacementPolicy.Strict) == "tile-area",
                "mainframe strict admitted a room below 50m2");
            Assert(MainframePlacementPolicy.RoomRejection(49.99f, true, 2, MainframePlacementPolicy.RelaxedRoom) == "tile-area",
                "mainframe relaxed-1 admitted a room below 50m2");
            Assert(MainframePlacementPolicy.RoomRejection(30f, true, 2, MainframePlacementPolicy.RelaxedSmallRoom) == null,
                "mainframe relaxed-2 rejected the 30m2 boundary");
            Assert(MainframePlacementPolicy.RoomRejection(29.99f, true, 1, MainframePlacementPolicy.RelaxedSmallRoom) == "tile-area",
                "mainframe relaxed-2 admitted a room below 30m2");
        }

        // ---------------------------------------------------------------- harness

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL: {name}: {ex.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
