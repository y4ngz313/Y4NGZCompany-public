using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Facility.Interior.Placement.Authored;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.ShadowRaid;
namespace Y4NGZCompany.Contracts._Shared
{
    internal static partial class MoonContractState
    {
        internal static float GetShadowRaidDrillDurationSecondsForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.ShadowRaidBalance.ForRisk(GetCurrentRiskTier()).DrillDurationSeconds.Value, 5f, 300f);
        }

        internal static int GetShadowRaidContainerCountForCurrentMoon(int availableCount)
        {
            if (availableCount <= 0)
                return 0;

            int count = ContractsBootstrap.ShadowRaidBalance.ForRisk(GetCurrentRiskTier()).ContainerCount.Value;
            return Mathf.Clamp(count, 1, availableCount);
        }

        private static List<MoonContractObjective> GetShadowRaidObjectives()
        {
            bool delivered = ShadowRaidContract.DrillDelivered;
            bool attached = ShadowRaidContract.DrillAttached;
            bool breached = ShadowRaidContract.DrillCompleted;
            bool hardDriveFound = ShadowRaidContract.HardDriveFound;
            int remaining = Mathf.CeilToInt(ShadowRaidContract.DrillRemainingSeconds);

            // The drill run is the whole middle of this contract. Mounting and holding the
            // container are real steps the crew performs, so they are milestones.
            bool mounted = attached || breached || hardDriveFound;
            bool held = breached || hardDriveFound;
            // The Blacksite squad's hold on the drive, from the replicated manifest
            // snapshots, and the one-way departure latch. Both read the same on host and clients.
            var possession = ShadowRaidContract.RefreshBlacksitePossession();
            bool driveExtracted = ShadowRaidContract.DriveExtracted;
            bool squadHolds = !driveExtracted && possession.IsHeld;
            bool squadAboard = squadHolds && possession.IsAboard;
            var objectives = new List<MoonContractObjective>();

            // The lost row leads the list the way PayloadContract's does, is Failed so the round-end
            // completion check (MoonContractRoundEndState.IsContractComplete) never counts the
            // contract complete, and is Lost so it renders dim.
            // Its copy is the two words the belt's terminal status uses; the card strikes
            // the title and writes no voided line for this row (ContractHudObjectivePresentation).
            if (driveExtracted)
                objectives.Add(new MoonContractObjective("DRIVE LOST", 0, 1, true, MoonContractObjectiveKind.Status, key: "shadow.blacksite", lost: true));

            // Possession leads the drill rows so the card selects this row while the squad has it.
            // It is emitted only while it does, so recovering the drive reverts the card by itself.
            // The belt carries the Shadow Raid drive instructions (for example
            // "Recover the hard drive from the Blacksite team") and the activity lines, so the
            // action row's lethal flag is the only card-side danger tint.
            if (squadHolds)
            {
                objectives.Add(new MoonContractObjective(
                    "Recover the hard drive from the Blacksite team", 0, 1, false, key: "shadow.blacksite.recover", lethal: squadAboard));
            }

            objectives.Add(new MoonContractObjective("Collect the drill from the drop ship", delivered || mounted ? 1 : 0, 1, driveExtracted, key: "shadow.drill.collect"));
            objectives.Add(new MoonContractObjective("Drop the drill in front of the container", mounted ? 1 : 0, 1, driveExtracted, key: "shadow.drill.mount"));
            objectives.Add(new MoonContractObjective("Wait for the drill to finish", held ? 1 : 0, 1, driveExtracted, key: "shadow.drill.hold"));
            objectives.Add(new MoonContractObjective("Recover the hard drive", hardDriveFound ? 1 : 0, 1, driveExtracted, key: "shadow.drive"));

            // The timer sits directly above the row it counts down for. The list can start with
            // the lost row or the possession row, so the slot is looked up.
            if (attached && !held && remaining > 0)
                objectives.Insert(IndexOfObjectiveKey(objectives, "shadow.drill.hold"), new MoonContractObjective(
                    $"DRILL \u00B7 {FormatCountdown(remaining)}",
                    0,
                    1,
                    kind: MoonContractObjectiveKind.Status,
                    // Explicit key: per-second countdown stays out of the signature.
                    key: "shadow.drill.timer"));

            return objectives;
        }

        /// <summary>
        /// The position of the row with <paramref name="key"/>, or the end of the list when
        /// it is not there. Used to place a status row beside the row it belongs to rather than at
        /// a literal index that the rows above it can move.
        /// </summary>
        private static int IndexOfObjectiveKey(List<MoonContractObjective> objectives, string key)
        {
            for (int i = 0; i < objectives.Count; i++)
                if (string.Equals(objectives[i].SignatureKey, key, StringComparison.Ordinal))
                    return i;
            return objectives.Count;
        }

        internal static bool TryBuildShadowRaidApprovedDungeonPool(RoundManager round, out IntWithRarity[] pool, out string reason)
            => TryBuildShadowRaidApprovedDungeonPool(round, round?.currentLevel, StartOfRound.Instance?.currentLevel, out pool, out reason);

        /// <summary>The Shadow Raid pool weighted by <paramref name="flowLevel"/>'s native flows, kept by
        /// <paramref name="eligibilityLevel"/>'s interior config.</summary>
        private static bool TryBuildShadowRaidApprovedDungeonPool(
            RoundManager round,
            SelectableLevel flowLevel,
            SelectableLevel eligibilityLevel,
            out IntWithRarity[] pool,
            out string reason)
        {
            pool = null;
            reason = "no RoundManager/current level";
            if (round == null || flowLevel == null || round.dungeonFlowTypes == null || round.dungeonFlowTypes.Length == 0)
                return false;

            IReadOnlyList<string> configuredFlows =
                AuthoredInteriorPlacementStore.GetConfiguredFlowNames(
                    AuthoredInteriorPlacementKinds.BlacksiteContainer);
            if (configuredFlows == null || configuredFlows.Count == 0)
            {
                reason = "no authored Shadow Raid placement flows are configured";
                return false;
            }

            var entries = new List<IntWithRarity>();
            var usedIds = new HashSet<int>();
            Dictionary<int, IntWithRarity> nativeEntries = BuildNativeDungeonFlowEntryMap(flowLevel.dungeonFlowTypes);

            for (int i = 0; i < round.dungeonFlowTypes.Length; i++)
            {
                nativeEntries.TryGetValue(i, out IntWithRarity nativeEntry);
                AddBreachDungeonFlowEntry(
                    round,
                    entries,
                    usedIds,
                    i,
                    nativeEntry != null ? Mathf.Max(1, nativeEntry.rarity) : 300,
                    nativeEntry?.overrideLevelAmbience,
                    configuredFlows);
            }

            if (entries.Count == 0)
            {
                reason = $"no dungeon flow matched authored Shadow Raid placement flow(s): {string.Join(", ", configuredFlows)}";
                return false;
            }

            string filterReason;
            entries = FilterDungeonFlowsForContract(round, eligibilityLevel, MoonContractType.ShadowRaid, entries, out filterReason);
            if (entries.Count == 0)
            {
                reason = $"all authored Shadow Raid dungeon flows were filtered by contract interior config: {filterReason}";
                return false;
            }

            pool = entries.ToArray();
            int nativeCount = entries.Count(entry => nativeEntries.ContainsKey(entry.id));
            reason = $"authored Shadow Raid flow(s) native={nativeCount}, globalFallback={entries.Count - nativeCount}: {string.Join(", ", entries.Select(entry => GetDungeonFlowName(round, entry.id)))}";
            if (!string.IsNullOrWhiteSpace(filterReason))
                reason += $"; {filterReason}";
            return true;
        }

        private static Dictionary<int, IntWithRarity> BuildNativeDungeonFlowEntryMap(IntWithRarity[] entries)
        {
            var result = new Dictionary<int, IntWithRarity>();
            if (entries == null)
                return result;

            for (int i = 0; i < entries.Length; i++)
            {
                IntWithRarity entry = entries[i];
                if (entry == null || entry.id < 0 || result.ContainsKey(entry.id))
                    continue;

                result.Add(entry.id, entry);
            }

            return result;
        }

        private static void AddBreachDungeonFlowEntry(
            RoundManager round,
            List<IntWithRarity> entries,
            HashSet<int> usedIds,
            int dungeonTypeId,
            int rarity,
            LevelAmbienceLibrary ambience,
            IReadOnlyList<string> configuredFlows)
        {
            if (round == null || usedIds.Contains(dungeonTypeId) || configuredFlows == null)
                return;
            if (round.dungeonFlowTypes == null || dungeonTypeId < 0 || dungeonTypeId >= round.dungeonFlowTypes.Length)
                return;

            string flowName = round.dungeonFlowTypes[dungeonTypeId]?.dungeonFlow?.name;
            if (string.IsNullOrWhiteSpace(flowName))
                return;

            bool configured = false;
            for (int i = 0; i < configuredFlows.Count; i++)
            {
                if (string.Equals(configuredFlows[i], flowName, StringComparison.OrdinalIgnoreCase))
                {
                    configured = true;
                    break;
                }
            }

            if (!configured)
                return;

            usedIds.Add(dungeonTypeId);
            entries.Add(new IntWithRarity(dungeonTypeId, Mathf.Max(1, rarity), ambience));
        }
    }
}
