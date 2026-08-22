using System;
using System.Collections.Generic;
using System.Text;
using DunGen;
using DunGen.Graph;
using UnityEngine;

using Y4NGZCore;
namespace Y4NGZCompany.Facility.Interior.Placement
{
    public static class InteriorProbeExporter
    {
        private static bool _flowInventoryLogged;
        private static int _lastDungeonHash;

        public static void ResetRunState()
        {
            _lastDungeonHash = 0;
        }

        public static void LogLoadedFlowInventory()
        {
            if (_flowInventoryLogged) return;
            _flowInventoryLogged = true;

            DungeonFlow[] flows = Resources.FindObjectsOfTypeAll<DungeonFlow>();
            Array.Sort(flows, (a, b) => string.Compare(a != null ? a.name : string.Empty, b != null ? b.name : string.Empty, StringComparison.Ordinal));
            CoreDiagnostics.Log?.LogInfo($"[Y4NGZ.InteriorPlacement] FLOW_INVENTORY loadedFlows={flows.Length}");
            for (int i = 0; i < flows.Length; i++)
            {
                DungeonFlow flow = flows[i];
                if (flow == null) continue;
                CoreDiagnostics.Log?.LogInfo($"[Y4NGZ.InteriorPlacement] FLOW idx={i} name='{flow.name}' nodes={SafeCount(flow)}");
            }
        }

        public static void ExportCurrentDungeonProbe(InteriorPlacementProfile profile)
        {
            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null) return;

            int hash = 17;
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
                hash = hash * 31 + (dungeon.AllTiles[i] != null ? dungeon.AllTiles[i].name.GetHashCode() : 0);
            if (_lastDungeonHash == hash) return;
            _lastDungeonHash = hash;

            CoreDiagnostics.Log?.LogInfo(
                $"[Y4NGZ.InteriorPlacement] DUNGEON_PROFILE key='{profile.ProfileKey}' flow='{profile.FlowName}' interior='{profile.InteriorName}' authoredRules={profile.HasAuthoredRules} tileCount={dungeon.AllTiles.Count}");

            if (!CoreDiagnostics.DetailedPlacementRejectLogging)
                return;

            List<Vector3> entrances = InteriorAnchorService.GetInteriorEntrancePositions();
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null) continue;
                Bounds b = tile.Bounds;
                float area = Mathf.Max(0f, b.size.x) * Mathf.Max(0f, b.size.z);
                int doorways = tile.UsedDoorways != null ? tile.UsedDoorways.Count : 0;
                bool entrance = PlacementValidator.IsEntranceTile(tile, entrances);
                float depth = InteriorAnchorService.GetTileDepth(tile);
                float path = InteriorAnchorService.EstimateTileEntrancePathDistance(tile, entrances);
                string verdict = BuildRoleVerdict(tile, entrances, entrance, area, path);
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.InteriorPlacement] TILE idx={i} name='{tile.name}' center=({b.center.x:0.00},{b.center.y:0.00},{b.center.z:0.00}) size=({b.size.x:0.00},{b.size.y:0.00},{b.size.z:0.00}) area={area:0.0} doorways={doorways} depth={depth:0.00} entrance={entrance} nearestEntrancePath={path:0.0} verdicts={verdict}");
            }
        }

        internal static string FormatReasons(IReadOnlyList<string> reasons)
        {
            if (reasons == null || reasons.Count == 0) return "none";
            var sb = new StringBuilder();
            for (int i = 0; i < reasons.Count; i++)
            {
                if (i > 0) sb.Append('|');
                sb.Append(reasons[i]);
            }
            return sb.ToString();
        }

        private static int SafeCount(DungeonFlow flow)
        {
            try { return flow.Nodes != null ? flow.Nodes.Count : 0; }
            catch { return 0; }
        }

        private static string BuildRoleVerdict(Tile tile, IReadOnlyList<Vector3> entrances, bool entrance, float area, float path)
        {
            bool hallway = LooksHallwayLike(tile.Bounds, area);
            bool deepEnough = path >= 24f;
            return "Mainframe=" + Verdict(!entrance && !hallway && area >= 45f && deepEnough) +
                   ",Alarm=" + Verdict(!hallway && area >= 28f && deepEnough) +
                   ",Vault=" + Verdict(!entrance && !hallway && area >= 32f) +
                   ",Camera=" + Verdict(!hallway && area >= 18f);
        }

        // Diagnostic verdicts use the service's strict tier so the exported
        // log agrees with what the placement service will actually reject.
        private static bool LooksHallwayLike(Bounds bounds, float area)
        {
            return Y4NGZCompany.Facility.Cameras.Placement.TileShapeClassifier.LooksHallwayLike(bounds, area, strict: true);
        }

        private static string Verdict(bool ok)
        {
            return ok ? "usable" : "fallback/reject";
        }
    }
}
