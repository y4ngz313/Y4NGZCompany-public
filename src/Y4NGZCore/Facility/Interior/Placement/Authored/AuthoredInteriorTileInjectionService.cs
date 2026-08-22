using System;
using System.Collections.Generic;
using DunGen;
using DunGen.Graph;
using UnityEngine;

using Y4NGZCore;
namespace Y4NGZCompany.Facility.Interior.Placement.Authored
{
    internal static class AuthoredInteriorTileInjectionService
    {
        private static readonly List<AppliedRule> AppliedRules = new List<AppliedRule>();
        private static readonly HashSet<string> ActiveRuleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Vector3 TemplateHoldingPosition = new Vector3(0f, -10000f, 0f);

        internal static void ResetRunState()
        {
            RestoreInjectedRules("run reset");
        }

        internal static void ApplyForLevel(RoundManager round, params string[] objectKinds)
        {
            RestoreInjectedRules("new generation");

            if (round?.currentLevel?.dungeonFlowTypes == null || round.dungeonFlowTypes == null)
                return;

            ApplyForFlowEntries(round, round.currentLevel.dungeonFlowTypes, objectKinds);
        }

        internal static void ApplyForApprovedFlows(RoundManager round, IReadOnlyList<IntWithRarity> approvedFlows, params string[] objectKinds)
        {
            ApplyForApprovedFlows(round, approvedFlows, true, objectKinds);
        }

        internal static void ApplyForApprovedFlows(
            RoundManager round,
            IReadOnlyList<IntWithRarity> approvedFlows,
            bool restoreExistingRules,
            params string[] objectKinds)
        {
            if (restoreExistingRules)
                RestoreInjectedRules("new approved-flow generation");

            ApplyForFlowEntries(round, approvedFlows, objectKinds);
        }

        internal static void RestoreInjectedRules(string reason)
        {
            if (AppliedRules.Count == 0)
            {
                ActiveRuleKeys.Clear();
                return;
            }

            int removed = 0;
            for (int i = 0; i < AppliedRules.Count; i++)
            {
                AppliedRule applied = AppliedRules[i];
                if (applied.Flow?.TileInjectionRules != null &&
                    applied.Rule != null &&
                    applied.Flow.TileInjectionRules.Remove(applied.Rule))
                {
                    removed++;
                }

                if (applied.Template != null)
                    UnityEngine.Object.Destroy(applied.Template);
                if (applied.TileSet != null)
                    UnityEngine.Object.Destroy(applied.TileSet);
            }

            AppliedRules.Clear();
            ActiveRuleKeys.Clear();
            CoreDiagnostics.Log?.LogInfo($"[Y4NGZ.AuthoredPlacement] TILE_INJECTION_RESTORE removed={removed} ({reason}).");
        }

        private static void ApplyForFlowEntries(RoundManager round, IReadOnlyList<IntWithRarity> flowEntries, params string[] objectKinds)
        {
            if (round?.dungeonFlowTypes == null || flowEntries == null || flowEntries.Count == 0)
                return;

            int applied = 0;
            int missing = 0;
            var processedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < flowEntries.Count; i++)
            {
                IntWithRarity entry = flowEntries[i];
                if (entry == null || entry.id < 0 || entry.id >= round.dungeonFlowTypes.Length)
                    continue;

                DungeonFlow flow = round.dungeonFlowTypes[entry.id]?.dungeonFlow;
                if (flow == null)
                    continue;

                string flowName = string.IsNullOrWhiteSpace(flow.name) ? $"#{entry.id}" : flow.name;
                for (int k = 0; objectKinds != null && k < objectKinds.Length; k++)
                {
                    string kind = AuthoredInteriorPlacementKinds.Normalize(objectKinds[k]);
                    if (!AuthoredInteriorPlacementKinds.CanForceTile(kind))
                        continue;

                    IReadOnlyList<AuthoredInteriorPlacementRecord> records =
                        AuthoredInteriorPlacementStore.GetRecordsForFlow(kind, flowName);
                    for (int r = 0; records != null && r < records.Count; r++)
                    {
                        AuthoredInteriorPlacementRecord record = records[r];
                        if (record == null || string.IsNullOrWhiteSpace(record.tileName))
                            continue;

                        string requestKey = AuthoredInteriorPlacementStore.BuildTileRequestKey(record);
                        string activeRuleKey = BuildActiveRuleKey(flowName, kind, requestKey);
                        if (!processedTargets.Add(activeRuleKey))
                            continue;
                        if (ActiveRuleKeys.Contains(activeRuleKey))
                            continue;

                        if (!TryApplyRequiredRule(flow, flowName, record, requestKey))
                        {
                            missing++;
                            CoreDiagnostics.Log?.LogWarning(
                                $"[Y4NGZ.AuthoredPlacement] TILE_INJECTION_SKIP kind={kind} flow='{flowName}' tile='{record.tileName}' reason=tile-prefab-not-in-flow.");
                            continue;
                        }

                        applied++;
                        ActiveRuleKeys.Add(activeRuleKey);
                    }
                }
            }

            if (applied > 0)
                CoreDiagnostics.Log?.LogInfo($"[Y4NGZ.AuthoredPlacement] TILE_INJECTION_APPLIED rules={applied} missing={missing}.");
        }

        private static bool TryApplyRequiredRule(DungeonFlow flow, string flowName, AuthoredInteriorPlacementRecord record, string requestKey)
        {
            if (flow == null || record == null || string.IsNullOrWhiteSpace(requestKey))
                return false;

            if (!TryFindTilePrefabInFlow(flow, record, out GameObject sourcePrefab, out TileSet sourceTileSet))
                return false;

            GameObject template = CreateMarkedTemplate(sourcePrefab, flowName, record, requestKey);
            if (template == null)
                return false;

            TileSet tileSet = ScriptableObject.CreateInstance<TileSet>();
            tileSet.name = $"Y4NGZAuthoredTileSet_{Sanitize(flowName)}_{Sanitize(record.objectKind)}_{Sanitize(record.tileName)}";
            tileSet.TileWeights = new GameObjectChanceTable { Weights = new List<GameObjectChance>() };
            if (sourceTileSet?.LockPrefabs != null)
                tileSet.LockPrefabs = new List<LockedDoorwayAssociation>(sourceTileSet.LockPrefabs);

            var chance = new GameObjectChance(template, 1f, 1f, tileSet)
            {
                Value = template,
                MainPathWeight = 1f,
                BranchPathWeight = 1f,
                TileSet = tileSet,
            };
            tileSet.TileWeights.Weights.Add(chance);

            var rule = new TileInjectionRule
            {
                TileSet = tileSet,
                NormalizedPathDepth = BuildDepthRange(record.normalizedPathDepth, 0.15f, 0.9f),
                NormalizedBranchDepth = BuildDepthRange(record.normalizedBranchDepth, 0f, 1f),
                CanAppearOnMainPath = true,
                CanAppearOnBranchPath = true,
                IsRequired = true,
                IsLocked = false,
                LockID = 0,
            };

            if (flow.TileInjectionRules == null)
                flow.TileInjectionRules = new List<TileInjectionRule>();
            flow.TileInjectionRules.Add(rule);
            AppliedRules.Add(new AppliedRule(flow, rule, tileSet, template));

            CoreDiagnostics.Log?.LogInfo(
                $"[Y4NGZ.AuthoredPlacement] TILE_INJECTION_RULE kind={record.objectKind} flow='{flowName}' tile='{record.tileName}' request='{requestKey}'.");
            return true;
        }

        private static GameObject CreateMarkedTemplate(GameObject sourcePrefab, string flowName, AuthoredInteriorPlacementRecord record, string requestKey)
        {
            if (sourcePrefab == null || record == null)
                return null;

            GameObject template = UnityEngine.Object.Instantiate(sourcePrefab);
            if (template == null)
                return null;

            template.name = $"{NormalizeTileName(sourcePrefab.name)}_Y4NGZAuthoredTemplate_{Mathf.Abs(requestKey.GetHashCode()):X8}";
            template.hideFlags = HideFlags.HideAndDontSave;
            template.transform.position = TemplateHoldingPosition;
            template.transform.rotation = Quaternion.identity;
            template.transform.localScale = sourcePrefab.transform.localScale;
            UnityEngine.Object.DontDestroyOnLoad(template);

            AuthoredInteriorTileMarker marker = template.GetComponent<AuthoredInteriorTileMarker>()
                                                ?? template.AddComponent<AuthoredInteriorTileMarker>();
            marker.FlowName = flowName ?? string.Empty;
            marker.TileName = record.tileName ?? string.Empty;
            marker.TileRequestKey = requestKey ?? string.Empty;
            return template;
        }

        private static bool TryFindTilePrefabInFlow(
            DungeonFlow flow,
            AuthoredInteriorPlacementRecord record,
            out GameObject prefab,
            out TileSet sourceTileSet)
        {
            prefab = null;
            sourceTileSet = null;
            if (flow == null || record == null)
                return false;

            foreach (TileSet tileSet in EnumerateNormalTileSets(flow))
            {
                if (tileSet?.TileWeights?.Weights == null)
                    continue;

                for (int i = 0; i < tileSet.TileWeights.Weights.Count; i++)
                {
                    GameObject candidate = tileSet.TileWeights.Weights[i]?.Value;
                    if (!TilePrefabMatches(candidate, record))
                        continue;

                    prefab = candidate;
                    sourceTileSet = tileSet;
                    return true;
                }
            }

            return TryFindTilePrefabGlobally(record, out prefab);
        }

        private static bool TryFindTilePrefabGlobally(AuthoredInteriorPlacementRecord record, out GameObject prefab)
        {
            prefab = null;
            if (record == null)
                return false;

            Tile[] tiles = Resources.FindObjectsOfTypeAll<Tile>();
            for (int i = 0; i < tiles.Length; i++)
            {
                Tile tile = tiles[i];
                GameObject candidate = tile != null ? tile.gameObject : null;
                if (candidate == null)
                    continue;

                string candidateName = candidate.name ?? string.Empty;
                if (candidateName.IndexOf("Y4NGZAuthoredTemplate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    candidateName.IndexOf("BreachAuthoredTemplate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    candidateName.IndexOf("MainframeAuthoredTemplate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    candidateName.IndexOf("DefuseAuthoredTemplate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    candidateName.IndexOf("DeadDropAuthoredTemplate", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (candidate.scene.IsValid() && candidate.scene.isLoaded)
                    continue;

                if (!TilePrefabMatches(candidate, record))
                    continue;

                prefab = candidate;
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.AuthoredPlacement] TILE_PREFAB_GLOBAL_MATCH kind={record.objectKind} tile='{record.tileName}' prefab='{candidate.name}'.");
                return true;
            }

            return false;
        }

        private static IEnumerable<TileSet> EnumerateNormalTileSets(DungeonFlow flow)
        {
            if (flow == null)
                yield break;

            if (flow.Nodes != null)
            {
                foreach (GraphNode node in flow.Nodes)
                {
                    if (node?.TileSets == null)
                        continue;

                    foreach (TileSet tileSet in node.TileSets)
                    {
                        if (tileSet != null)
                            yield return tileSet;
                    }
                }
            }

            if (flow.Lines != null)
            {
                foreach (GraphLine line in flow.Lines)
                {
                    if (line?.DungeonArchetypes == null)
                        continue;

                    foreach (DungeonArchetype archetype in line.DungeonArchetypes)
                    {
                        foreach (TileSet tileSet in EnumerateArchetypeTileSets(archetype))
                            yield return tileSet;
                    }
                }
            }

            if (flow.TileInjectionRules != null)
            {
                foreach (TileInjectionRule rule in flow.TileInjectionRules)
                {
                    if (rule?.TileSet != null)
                        yield return rule.TileSet;
                }
            }
        }

        private static IEnumerable<TileSet> EnumerateArchetypeTileSets(DungeonArchetype archetype)
        {
            if (archetype == null)
                yield break;

            foreach (TileSet tileSet in EnumerateTileSetList(archetype.TileSets))
                yield return tileSet;
            foreach (TileSet tileSet in EnumerateTileSetList(archetype.BranchStartTileSets))
                yield return tileSet;
            foreach (TileSet tileSet in EnumerateTileSetList(archetype.BranchCapTileSets))
                yield return tileSet;
        }

        private static IEnumerable<TileSet> EnumerateTileSetList(IEnumerable<TileSet> tileSets)
        {
            if (tileSets == null)
                yield break;

            foreach (TileSet tileSet in tileSets)
            {
                if (tileSet != null)
                    yield return tileSet;
            }
        }

        private static bool TilePrefabMatches(GameObject candidate, AuthoredInteriorPlacementRecord record)
        {
            if (candidate == null || record == null)
                return false;
            if (!string.Equals(NormalizeTileName(candidate.name), NormalizeTileName(record.tileName), StringComparison.OrdinalIgnoreCase))
                return false;
            return record.tileBoundsSize.sqrMagnitude <= 1e-6f || TilePrefabSizeMatches(candidate, record.tileBoundsSize);
        }

        private static bool TilePrefabSizeMatches(GameObject prefab, Vector3 savedSize)
        {
            Tile tile = prefab != null ? prefab.GetComponent<Tile>() : null;
            if (tile == null)
                return true;

            Bounds bounds = tile.Bounds;
            Vector3 current = bounds.size;
            float savedMin = Mathf.Min(Mathf.Abs(savedSize.x), Mathf.Abs(savedSize.z));
            float savedMax = Mathf.Max(Mathf.Abs(savedSize.x), Mathf.Abs(savedSize.z));
            float currentMin = Mathf.Min(Mathf.Abs(current.x), Mathf.Abs(current.z));
            float currentMax = Mathf.Max(Mathf.Abs(current.x), Mathf.Abs(current.z));
            float spanError = Mathf.Abs(savedMin - currentMin) + Mathf.Abs(savedMax - currentMax);
            float heightError = Mathf.Abs(Mathf.Abs(savedSize.y) - Mathf.Abs(current.y));
            float savedArea = savedMin * savedMax;
            float currentArea = currentMin * currentMax;
            float areaError = Mathf.Abs(savedArea - currentArea);
            return spanError < 2.25f || (areaError < Mathf.Max(6f, savedArea * 0.08f) && heightError < 2.5f);
        }

        private static FloatRange BuildDepthRange(float savedDepth, float fallbackMin, float fallbackMax)
        {
            if (savedDepth > 0.0001f && savedDepth < 0.9999f)
            {
                float min = Mathf.Clamp01(savedDepth - 0.18f);
                float max = Mathf.Clamp01(savedDepth + 0.18f);
                if (max - min >= 0.05f)
                    return new FloatRange(min, max);
            }

            return new FloatRange(fallbackMin, fallbackMax);
        }

        private static string NormalizeTileName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return value.Replace("(Clone)", string.Empty).Trim();
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "unknown";

            char[] chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '_' && chars[i] != '-')
                    chars[i] = '_';
            }

            return new string(chars);
        }

        private static string BuildActiveRuleKey(string flowName, string kind, string requestKey)
        {
            return $"{flowName ?? string.Empty}|{AuthoredInteriorPlacementKinds.Normalize(kind)}|{requestKey ?? string.Empty}";
        }

        private readonly struct AppliedRule
        {
            internal readonly DungeonFlow Flow;
            internal readonly TileInjectionRule Rule;
            internal readonly TileSet TileSet;
            internal readonly GameObject Template;

            internal AppliedRule(DungeonFlow flow, TileInjectionRule rule, TileSet tileSet, GameObject template)
            {
                Flow = flow;
                Rule = rule;
                TileSet = tileSet;
                Template = template;
            }
        }
    }
}
