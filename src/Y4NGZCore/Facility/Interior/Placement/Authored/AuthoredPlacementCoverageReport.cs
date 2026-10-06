using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using DunGen.Graph;
using UnityEngine;

using Y4NGZCore;
namespace Y4NGZCompany.Facility.Interior.Placement.Authored
{
    internal static class AuthoredPlacementCoverageReport
    {
        private const string ReportFileName = "authored-placement-coverage.txt";
        private const string ReportFolderName = Core.Y4NGZCompanyPaths.LocalDataDirName;

        internal static string ReportPath => Path.Combine(Paths.ConfigPath, ReportFolderName, ReportFileName);

        internal static void WriteReport(string reason)
        {
            try
            {
                Dictionary<string, FlowCounts> flows = LoadAuthoredCounts();
                AddLoadedDungeonFlows(flows);
                AddRegisteredDungeonFlows(flows);

                string report = BuildReport(flows, reason);
                Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
                File.WriteAllText(ReportPath, report);
                CoreDiagnostics.Log?.LogInfo($"[Y4NGZ.AuthoredPlacement] Coverage report written to '{ReportPath}' ({flows.Count} interiors, reason={reason ?? "unspecified"}).");
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning($"[Y4NGZ.AuthoredPlacement] Failed writing coverage report '{ReportPath}': {ex.Message}");
            }
        }

        private static Dictionary<string, FlowCounts> LoadAuthoredCounts()
        {
            var flows = new Dictionary<string, FlowCounts>(StringComparer.OrdinalIgnoreCase);
            string path = AuthoredInteriorPlacementStore.LocalProfilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return flows;

            // #591: same file, same reader as the store that writes it. Reading it
            // back through JsonUtility reported zero coverage on any profile where
            // FixPluginTypesSerialization was not active.
            AuthoredInteriorPlacementProfile profile = AuthoredInteriorPlacementStore.ReadProfile(File.ReadAllText(path));
            if (profile?.placements == null)
                return flows;

            for (int i = 0; i < profile.placements.Count; i++)
            {
                AuthoredInteriorPlacementRecord record = profile.placements[i];
                if (record == null || string.IsNullOrWhiteSpace(record.flowName))
                    continue;

                FlowCounts counts = EnsureFlow(flows, record.flowName.Trim());
                counts.Total++;
                string kind = AuthoredInteriorPlacementKinds.Normalize(record.objectKind);
                TileCounts tile = counts.EnsureTile(record.tileName);
                tile.Total++;
                switch (kind)
                {
                    case AuthoredInteriorPlacementKinds.Mainframe:
                        counts.Mainframes++;
                        tile.Mainframes++;
                        break;
                    case AuthoredInteriorPlacementKinds.Vault:
                        counts.CompanyStashes++;
                        tile.CompanyStashes++;
                        break;
                    case AuthoredInteriorPlacementKinds.DeadDropBomb:
                        counts.DefuseBombs++;
                        tile.DefuseBombs++;
                        break;
                    case AuthoredInteriorPlacementKinds.BlacksiteContainer:
                        counts.ShippingContainers++;
                        tile.ShippingContainers++;
                        break;
                    case AuthoredInteriorPlacementKinds.CctvCamera:
                        counts.CctvCameras++;
                        tile.CctvCameras++;
                        break;
                }
            }

            return flows;
        }

        private static void AddLoadedDungeonFlows(Dictionary<string, FlowCounts> flows)
        {
            DungeonFlow[] loadedFlows = Resources.FindObjectsOfTypeAll<DungeonFlow>();
            if (loadedFlows == null)
                return;

            for (int i = 0; i < loadedFlows.Length; i++)
            {
                DungeonFlow flow = loadedFlows[i];
                if (flow == null || string.IsNullOrWhiteSpace(flow.name))
                    continue;

                FlowCounts counts = EnsureFlow(flows, flow.name.Trim());
                counts.LoadedInGame = true;
                counts.NodeCount = SafeNodeCount(flow);
            }
        }

        private static void AddRegisteredDungeonFlows(Dictionary<string, FlowCounts> flows)
        {
            try
            {
                var entries = RoundManager.Instance?.dungeonFlowTypes;
                if (entries == null)
                    return;

                for (int i = 0; i < entries.Length; i++)
                {
                    DungeonFlow flow = entries[i]?.dungeonFlow;
                    if (flow == null || string.IsNullOrWhiteSpace(flow.name))
                        continue;

                    FlowCounts counts = EnsureFlow(flows, flow.name.Trim());
                    counts.LoadedInGame = true;
                    counts.NodeCount = SafeNodeCount(flow);
                }
            }
            catch
            {
            }
        }

        private static FlowCounts EnsureFlow(Dictionary<string, FlowCounts> flows, string flowName)
        {
            string key = string.IsNullOrWhiteSpace(flowName) ? "unknown-flow" : flowName.Trim();
            if (flows.TryGetValue(key, out FlowCounts existing))
                return existing;

            var created = new FlowCounts(key);
            flows[key] = created;
            return created;
        }

        private static string BuildReport(Dictionary<string, FlowCounts> flows, string reason)
        {
            var names = new List<string>(flows.Keys);
            names.Sort(StringComparer.OrdinalIgnoreCase);

            int authored = 0;
            int zero = 0;
            for (int i = 0; i < names.Count; i++)
            {
                FlowCounts counts = flows[names[i]];
                if (counts.Total > 0)
                    authored++;
                else
                    zero++;
            }

            var sb = new StringBuilder();
            sb.AppendLine("Y4NGZ Authored Placement Coverage");
            sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            sb.AppendLine("Reason: " + (string.IsNullOrWhiteSpace(reason) ? "unspecified" : reason.Trim()));
            sb.AppendLine("Source: " + AuthoredInteriorPlacementStore.LocalProfilePath);
            sb.AppendLine("Note: Counts come from the canonical authored placement JSON. Zero-count interiors come from registered/loaded DungeonFlow resources discovered this run.");
            sb.AppendLine();
            sb.AppendLine("Summary");
            sb.AppendLine("interiors listed: " + names.Count);
            sb.AppendLine("with authored placements: " + authored);
            sb.AppendLine("with zero authored placements: " + zero);
            sb.AppendLine();

            for (int i = 0; i < names.Count; i++)
            {
                FlowCounts counts = flows[names[i]];
                sb.Append(counts.FlowName)
                    .Append(" authored mainframes: ").Append(counts.Mainframes)
                    .Append(", company stashes: ").Append(counts.CompanyStashes)
                    .Append(", defuse bombs: ").Append(counts.DefuseBombs)
                    .Append(", shipping containers (blacksite-container): ").Append(counts.ShippingContainers)
                    .Append(", cctv cameras: ").Append(counts.CctvCameras)
                    .Append(", loaded in game: ").Append(counts.LoadedInGame ? "yes" : "not seen this run")
                    .Append(", dungeon flow nodes: ").Append(counts.NodeCount)
                    .AppendLine();

                var tileNames = new List<string>(counts.Tiles.Keys);
                tileNames.Sort(StringComparer.OrdinalIgnoreCase);
                for (int tileIndex = 0; tileIndex < tileNames.Count; tileIndex++)
                {
                    TileCounts tile = counts.Tiles[tileNames[tileIndex]];
                    sb.Append("  tile: ").Append(tile.TileName)
                        .Append(" | total: ").Append(tile.Total)
                        .Append(" | mainframes: ").Append(tile.Mainframes)
                        .Append(" | company stashes: ").Append(tile.CompanyStashes)
                        .Append(" | defuse bombs: ").Append(tile.DefuseBombs)
                        .Append(" | shipping containers: ").Append(tile.ShippingContainers)
                        .Append(" | cctv cameras: ").Append(tile.CctvCameras)
                        .AppendLine();
                }
            }

            return sb.ToString();
        }

        private static int SafeNodeCount(DungeonFlow flow)
        {
            try
            {
                return flow?.Nodes != null ? flow.Nodes.Count : 0;
            }
            catch
            {
                return 0;
            }
        }

        private sealed class FlowCounts
        {
            internal readonly string FlowName;
            internal bool LoadedInGame;
            internal int NodeCount;
            internal int Total;
            internal int Mainframes;
            internal int CompanyStashes;
            internal int DefuseBombs;
            internal int ShippingContainers;
            internal int CctvCameras;
            internal readonly Dictionary<string, TileCounts> Tiles =
                new Dictionary<string, TileCounts>(StringComparer.OrdinalIgnoreCase);

            internal FlowCounts(string flowName)
            {
                FlowName = flowName;
            }

            internal TileCounts EnsureTile(string tileName)
            {
                string key = string.IsNullOrWhiteSpace(tileName) ? "unknown-tile" : tileName.Trim();
                if (Tiles.TryGetValue(key, out TileCounts existing))
                    return existing;
                var created = new TileCounts(key);
                Tiles[key] = created;
                return created;
            }
        }

        private sealed class TileCounts
        {
            internal readonly string TileName;
            internal int Total;
            internal int Mainframes;
            internal int CompanyStashes;
            internal int DefuseBombs;
            internal int ShippingContainers;
            internal int CctvCameras;

            internal TileCounts(string tileName)
            {
                TileName = tileName;
            }
        }
    }
}
