using System;
using System.Collections.Generic;
using System.Text;
using DunGen;
using DunGen.Graph;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    public sealed class InteriorPlacementProfile
    {
        public string FlowName { get; }
        public string InteriorName { get; }
        public string TileFingerprint { get; }
        public string ProfileKey { get; }
        public bool HasAuthoredRules { get; }

        private InteriorPlacementProfile(string flowName, string interiorName, string tileFingerprint, bool hasAuthoredRules)
        {
            FlowName = string.IsNullOrEmpty(flowName) ? "unknown-flow" : flowName;
            InteriorName = string.IsNullOrEmpty(interiorName) ? "unknown-interior" : interiorName;
            TileFingerprint = string.IsNullOrEmpty(tileFingerprint) ? "empty" : tileFingerprint;
            HasAuthoredRules = hasAuthoredRules;
            ProfileKey = $"{FlowName}|{InteriorName}|{TileFingerprint}";
        }

        public static InteriorPlacementProfile Detect(Dungeon dungeon)
        {
            string flowName = ResolveFlowName(dungeon);
            string interiorName = ResolveInteriorName(dungeon, flowName);
            string fingerprint = BuildTileFingerprint(dungeon);
            bool authored = IsAuthored(flowName, interiorName);
            return new InteriorPlacementProfile(flowName, interiorName, fingerprint, authored);
        }

        private static string ResolveFlowName(Dungeon dungeon)
        {
            try
            {
                DungeonFlow flow = RoundManager.Instance?.dungeonGenerator?.Generator?.DungeonFlow;
                if (flow != null && !string.IsNullOrEmpty(flow.name)) return flow.name;
            }
            catch
            {
            }

            try
            {
                DungeonFlow flow = dungeon?.DungeonFlow;
                if (flow != null && !string.IsNullOrEmpty(flow.name)) return flow.name;
            }
            catch
            {
            }

            return "unknown-flow";
        }

        private static string ResolveInteriorName(Dungeon dungeon, string flowName)
        {
            string dungeonName = dungeon != null && !string.IsNullOrEmpty(dungeon.name) ? dungeon.name : null;
            if (!string.IsNullOrEmpty(dungeonName)) return dungeonName;
            return flowName;
        }

        private static string BuildTileFingerprint(Dungeon dungeon)
        {
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
                return "tiles0";

            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            int tileCount = 0;
            int doorwayCount = 0;
            float areaBucket = 0f;
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null) continue;
                tileCount++;
                doorwayCount += tile.UsedDoorways != null ? tile.UsedDoorways.Count : 0;
                Bounds b = tile.Bounds;
                areaBucket += Mathf.Round(Mathf.Max(0f, b.size.x * b.size.z) / 25f) * 25f;
                string key = NormalizeTileName(tile.name);
                counts.TryGetValue(key, out int current);
                counts[key] = current + 1;
            }

            var names = new List<string>(counts.Keys);
            names.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder();
            sb.Append("tiles").Append(tileCount).Append("_doors").Append(doorwayCount).Append("_area").Append(Mathf.RoundToInt(areaBucket));
            int limit = Mathf.Min(8, names.Count);
            for (int i = 0; i < limit; i++)
                sb.Append('_').Append(names[i]).Append('x').Append(counts[names[i]]);
            return sb.ToString();
        }

        private static string NormalizeTileName(string value)
        {
            if (string.IsNullOrEmpty(value)) return "unnamed";
            string trimmed = value.Replace("(Clone)", string.Empty).Trim();
            return trimmed.Length == 0 ? "unnamed" : trimmed;
        }

        private static bool IsAuthored(string flowName, string interiorName)
        {
            return Contains(flowName, "factory") ||
                   Contains(flowName, "mansion") ||
                   Contains(flowName, "manor") ||
                   Contains(interiorName, "factory") ||
                   Contains(interiorName, "mansion") ||
                   Contains(interiorName, "manor");
        }

        private static bool Contains(string value, string token)
        {
            return !string.IsNullOrEmpty(value) &&
                   value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
