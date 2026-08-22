using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DunGen;
using GameNetcodeStuff;
using HarmonyLib;
using Y4NGZCompany.Facility.Interior.Placement.Authored;
using Unity.Netcode;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.BlackoutAudit;
using Y4NGZCompany.Contracts.ShadowRaid;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZCompany.Escalations._Shared;
using Y4NGZCompany.Facility.Interior;
using Y4NGZCompany.Experience.UITheme;
namespace Y4NGZCompany.Contracts._Shared
{
    internal static class MoonContractLguBridge
    {
        internal static void ApplyCurrentContractToLGU(string reason)
        {
            ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Legacy contract bridge skipped ({reason}).");
        }
    }

    [HarmonyPatch(typeof(GrabbableObject), "GrabItem")]
    internal static class MoonContractScrapGrabStatsPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GrabbableObject __instance)
        {
            BreachHardDriveItem drive = __instance != null
                ? __instance.GetComponent<BreachHardDriveItem>()
                : null;
            return drive == null
                || drive.SoldierCarrierNetworkId == 0UL && !drive.Extracted;
        }

        [HarmonyPostfix]
        private static void Postfix(GrabbableObject __instance)
        {
            BreachHardDriveItem drive = __instance != null
                ? __instance.GetComponent<BreachHardDriveItem>()
                : null;
            if (drive != null
                && (drive.SoldierCarrierNetworkId != 0UL || drive.Extracted))
            {
                return;
            }
            MoonContractRoundStats.RecordScrapGrabbed(__instance);
        }
    }

    [HarmonyPatch]
    internal static class BlacksiteSoldierHeldDriveGrabGuardPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(PlayerControllerB),
                "GrabObjectServerRpc",
                new[] { typeof(NetworkObjectReference) });
        }

        private static bool Prefix(NetworkObjectReference grabbedObject)
        {
            NetworkObjectReference reference = grabbedObject;
            if (!reference.TryGet(out NetworkObject networkObject) || networkObject == null)
                return true;
            BreachHardDriveItem drive = networkObject.GetComponent<BreachHardDriveItem>();
            return drive == null
                || drive.SoldierCarrierNetworkId == 0UL && !drive.Extracted;
        }
    }

    [HarmonyPatch(typeof(StartOfRound))]
    internal static class MoonContractStartOfRoundPatches
    {
        [HarmonyPatch("SetShipReadyToLand")]
        [HarmonyPostfix]
        private static void SetShipReadyToLand_Postfix()
        {
            MoonContractRoundStats.Reset("ship ready to land");
            MoonContractState.ResetRunState();
            // New orbit: release the previous route's contract lock and roll a
            // fresh assignment table for the day.
            MoonContractState.RefreshAssignments("ship ready to land", force: true, clearLocks: true);
        }

        [HarmonyPatch("ChangeLevel")]
        [HarmonyPostfix]
        private static void ChangeLevel_Postfix()
        {
            MoonContractState.RefreshAssignments("level route changed");
            // Pin the destination's currently-displayed contract on every route
            // path (vanilla `route`, nav mods), not just LGUTerminal's
            // AttemptRoute, so landing reads the same contract the player saw.
            SelectableLevel destination = StartOfRound.Instance?.currentLevel;
            if (destination != null)
                MoonContractState.LockContractForLevelId(destination.levelID, "level route changed");
            MoonContractLguBridge.ApplyCurrentContractToLGU("route changed");
        }

        [HarmonyPatch("StartGame")]
        [HarmonyPrefix]
        private static void StartGame_Prefix()
        {
            MoonContractRoundStats.Reset("start game");
            MoonContractLguBridge.ApplyCurrentContractToLGU("start game");
            MoonContractState.PrimeCurrentContractForRound();
            MoonContractRoundEndState.CaptureRoundStartContractSnapshot("start game");
            // #451: nothing from the previous round's presentation may survive into
            // this one. Idempotent — the discard path inside the snapshot capture
            // normally covers it, but a landing is the last point at which a stuck
            // HUD is still recoverable without a restart.
            ContractPerformanceReportUi.ForceRestoreRoundEndHudSuppression("start game");
            // Absolute last resort: a takeover interrupted by a scene change can
            // leave claims behind too. Landing is takeover-free by construction, so
            // anything the registry still holds here is a leak, and one log line
            // proves whether there was one.
            if (!Y4NGZCompany.ShipSystems.Takeover.TakeoverManager.IsActive)
                HudSuppressionRegistry.ForceRestoreAll("start game");
        }

        [HarmonyPatch("ShipLeave")]
        [HarmonyPostfix]
        private static void ShipLeave_Postfix()
        {
            MoonContractRoundEndState.CaptureCurrentOutcomeIfMissing("ship leave");
            // #540: the outcome above is captured first, so the round is already decided by the
            // time the escalations are told to hold. Their entities stay on the moon until
            // vanilla's own sweep clears it (MoonContractEscalationDepartureSweepPatch below)
            // rather than blinking out on the frame the lever's RPC lands.
            MoonContractState.ResetRunState(deferEntityTeardown: true);
        }
    }

    [HarmonyPatch(typeof(RoundManager), "GenerateNewFloor")]
    internal static class BlackoutDungeonFlowPatch
    {
        private static SelectableLevel _overrideLevel;
        private static IntWithRarity[] _originalFlows;

        [HarmonyPrefix]
        private static void Prefix(RoundManager __instance)
        {
            Restore();

            try
            {
                AuthoredPlacementCoverageReport.WriteReport("before floor generation");
                if (__instance == null || __instance.currentLevel == null)
                    return;

                // Mainframe and Company Stash authored placements are post-generation
                // candidates only. Do not force their tiles into the dungeon flow.

                MoonContractType contract = MoonContractState.GetCurrentContract();
                // #446: this line used to carry only the contract context, which left the
                // generation inputs invisible right where the Session 3 blackout starts. The
                // flow itself is not picked until later inside GenerateNewFloor (vanilla rolls
                // it from currentLevel.dungeonFlowTypes, and LethalLevelLoader's transpiler
                // writes the size scalar after this prefix), so the flow name, final DungeonSize
                // and tile-set/branch counts land in the companion
                // "[MoonContracts.GenWatch] Floor generation parameters resolved" line emitted
                // from DungeonGenerator.Generate. What is already known here is logged here.
                DungeonGenerator generator = __instance.dungeonGenerator != null
                    ? __instance.dungeonGenerator.Generator
                    : null;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Floor generation contract gate: roundLevel={MoonContractState.GetLevelDebugName(__instance.currentLevel)}, "
                    + $"{MoonContractState.GetCurrentContractDebugContext()}, "
                    + $"factorySizeMultiplier={__instance.currentLevel.factorySizeMultiplier:0.###}, "
                    + $"mapSizeMultiplier={__instance.mapSizeMultiplier:0.###}, "
                    + $"incomingDungeonSize={(generator != null ? generator.LengthMultiplier.ToString("0.###") : "<no generator>")}, "
                    + $"maxAttemptCount={(generator != null ? generator.MaxAttemptCount.ToString() : "<no generator>")}, "
                    + $"candidateFlows={(__instance.currentLevel.dungeonFlowTypes != null ? __instance.currentLevel.dungeonFlowTypes.Length : 0)}, "
                    + $"softCap={(ContractsBootstrap.DungeonSizeSoftCap != null && ContractsBootstrap.DungeonSizeSoftCap.Value > 0f ? ContractsBootstrap.DungeonSizeSoftCap.Value.ToString("0.###") : "disabled")}.");
                IntWithRarity[] approvedFlows;
                string reason;
                string label;
                if (contract == MoonContractType.BlackoutAudit)
                {
                    if (!MoonContractState.TryBuildBlackoutApprovedDungeonPool(__instance, out approvedFlows, out reason))
                    {
                        ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Blackout Audit could not force an approved interior: {reason}.");
                        return;
                    }

                    label = "Blackout Audit";
                }
                else if (contract == MoonContractType.ShadowRaid)
                {
                    if (!MoonContractState.TryBuildShadowRaidApprovedDungeonPool(__instance, out approvedFlows, out reason))
                    {
                        ContractsBootstrap.Log?.LogWarning($"[MoonContracts.ShadowRaid] Shadow Raid could not force an authored interior: {reason}.");
                        return;
                    }

                    label = "Shadow Raid";
                }
                else if (contract == MoonContractType.Defuse)
                {
                    if (!MoonContractState.TryBuildDefuseApprovedDungeonPool(__instance, out approvedFlows, out reason))
                    {
                        ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Defuse] Defuse could not force an authored interior: {reason}.");
                        return;
                    }

                    label = "Defuse";
                }
                else
                {
                    return;
                }

                _overrideLevel = __instance.currentLevel;
                _originalFlows = __instance.currentLevel.dungeonFlowTypes;
                __instance.currentLevel.dungeonFlowTypes = approvedFlows;
                if (contract == MoonContractType.ShadowRaid)
                {
                    AuthoredInteriorTileInjectionService.ApplyForApprovedFlows(
                        __instance,
                        approvedFlows,
                        false,
                        AuthoredInteriorPlacementKinds.BlacksiteContainer);
                }
                else if (contract == MoonContractType.Defuse)
                {
                    AuthoredInteriorTileInjectionService.ApplyForApprovedFlows(
                        __instance,
                        approvedFlows,
                        false,
                        AuthoredInteriorPlacementKinds.DeadDropBomb);
                }
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts] {label} forcing approved interior pool for {__instance.currentLevel.PlanetName}: {reason}.");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogError($"[MoonContracts] Contract interior override failed before generation: {e}");
            }
        }

        [HarmonyPostfix]
        private static void Postfix(RoundManager __instance)
        {
            Restore();
            MoonContractState.ForceCurrentBlackoutPowerOff("floor generated");
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
                AuthoredInteriorTileInjectionService.RestoreInjectedRules("generation finalizer");

            Restore();
            return __exception;
        }

        private static void Restore()
        {
            if (_overrideLevel == null)
                return;

            _overrideLevel.dungeonFlowTypes = _originalFlows;
            _overrideLevel = null;
            _originalFlows = null;
        }
    }

    [HarmonyPatch(typeof(RoundManager), "FinishGeneratingLevel")]
    internal static class BreachAuthoredTileInjectionCleanupPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            AuthoredInteriorTileInjectionService.RestoreInjectedRules("finished generating level");
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                AuthoredInteriorTileInjectionService.RestoreInjectedRules("generation finalizer");
            }
            return __exception;
        }
    }

    [HarmonyPatch(typeof(RoundManager), "SpawnMapObjects")]
    internal static class BlackoutBreakerSpawnMapObjectPatch
    {
        [HarmonyPrefix]
        private static void Prefix(RoundManager __instance)
        {
            try
            {
                if (MoonContractState.TryPrepareBlackoutVanillaBreakerSpawns(__instance, out string reason))
                {
                    ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Blackout Audit prepared vanilla breaker spawns: {reason}.");
                }
                else if (MoonContractState.GetCurrentContract() == MoonContractType.BlackoutAudit)
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Blackout Audit could not prepare vanilla breaker spawns: {reason}.");
                }
            }
            catch (Exception e)
            {
                MoonContractState.RestoreBlackoutVanillaBreakerSpawnCurves(__instance);
                ContractsBootstrap.Log?.LogError($"[MoonContracts] Blackout Audit breaker spawn preparation failed: {e}");
            }
        }

        [HarmonyPostfix]
        private static void Postfix(RoundManager __instance)
        {
            MoonContractState.RestoreBlackoutVanillaBreakerSpawnCurves(__instance);
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(RoundManager __instance, Exception __exception)
        {
            MoonContractState.RestoreBlackoutVanillaBreakerSpawnCurves(__instance);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(RoundManager), "RefreshLightsList")]
    internal static class BlackoutRefreshLightsPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            MoonContractState.ForceCurrentBlackoutPowerOff("lights list refreshed", validateSupport: false);
            MoonContractState.LogInteriorPowerState("lights list refreshed");
        }
    }

    // #292: vanilla rolls an 8% seeded dark start here (SetPowerOffAtStart ->
    // TurnBreakerSwitchesOff). Its own Debug.Log lines never reach LogOutput.log, so a
    // "lights all off" report could not be told apart from a mod bug. This postfix is
    // observation only: it reads the flag vanilla just set and logs which branch rolled.
    [HarmonyPatch(typeof(RoundManager), "SetPowerOffAtStart")]
    internal static class VanillaDarkStartDiagnosticPatch
    {
        [HarmonyPostfix]
        private static void Postfix(RoundManager __instance)
        {
            try
            {
                bool darkStart = __instance != null && __instance.powerOffPermanently;
                int mapSeed = StartOfRound.Instance != null ? StartOfRound.Instance.randomMapSeed : 0;
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts] Vanilla SetPowerOffAtStart rolled {(darkStart ? "DARK START (breaker switches turned off)" : "normal power")} (powerOffPermanently={darkStart}, mapSeed={mapSeed}).");
                MoonContractState.LogInteriorPowerState("vanilla SetPowerOffAtStart");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts] Vanilla dark-start diagnostic skipped: {e.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(BreakerBox), nameof(BreakerBox.SwitchBreaker))]
    internal static class BlackoutBreakerSwitchPatch
    {
        [HarmonyPostfix]
        private static void Postfix(BreakerBox __instance, bool on)
        {
            if (on)
                MoonContractState.NotifyBreakerPowerRestored(__instance);
        }
    }

    /// <summary>
    /// #406: latches who flipped a breaker switch so the Blackout Audit completion is attributed.
    /// Both hooks are prefixes because the switch's UnityEvent reaches
    /// <c>BreakerBox.SwitchBreaker</c> from inside the patched bodies - a postfix would latch the
    /// actor after the audit had already decided it was complete.
    /// </summary>
    [HarmonyPatch(typeof(AnimatedObjectTrigger), nameof(AnimatedObjectTrigger.TriggerAnimation))]
    internal static class BlackoutBreakerLocalTriggerPatch
    {
        [HarmonyPrefix]
        private static void Prefix(AnimatedObjectTrigger __instance, PlayerControllerB playerWhoTriggered)
        {
            if (playerWhoTriggered == null || !BlackoutBreakerActorHooks.IsBreakerSwitch(__instance))
                return;

            BlackoutBreakerActorLatch.Latch(playerWhoTriggered);
        }
    }

    /// <summary>
    /// The replicated half: this RPC carries the actor index to every machine, so a switch a
    /// remote client flipped is still attributable on the host, which is the only machine allowed
    /// to author a progression event.
    /// </summary>
    [HarmonyPatch(typeof(AnimatedObjectTrigger), "UpdateAnimClientRpc")]
    internal static class BlackoutBreakerReplicatedTriggerPatch
    {
        [HarmonyPrefix]
        private static void Prefix(AnimatedObjectTrigger __instance, int playerWhoTriggered)
        {
            if (playerWhoTriggered < 0 || !BlackoutBreakerActorHooks.IsBreakerSwitch(__instance))
                return;

            BlackoutBreakerActorLatch.LatchByPlayerIndex(playerWhoTriggered);
        }
    }

    internal static class BlackoutBreakerActorHooks
    {
        /// <summary>
        /// Cheap gate first: almost every animated trigger in a run is a door, and only a
        /// Blackout Audit round cares who touched a breaker at all.
        /// </summary>
        internal static bool IsBreakerSwitch(AnimatedObjectTrigger trigger)
        {
            if (trigger == null || MoonContractState.GetCurrentContract() != MoonContractType.BlackoutAudit)
                return false;

            try
            {
                return trigger.GetComponentInParent<BreakerBox>() != null;
            }
            catch
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(Terminal), "TextPostProcess")]
    internal static class MoonContractTerminalTextPatch
    {
        private const string MarkerPrefix = "[LGU_CONTRACT_";
        private const string MarkerSuffix = "]";

        [HarmonyPrefix]
        private static void Prefix(Terminal __instance, ref string modifiedDisplayText)
        {
            if (string.IsNullOrEmpty(modifiedDisplayText))
                return;

            int index = 0;
            int searchFrom = 0;
            while (true)
            {
                int found = modifiedDisplayText.IndexOf("[planetTime]", searchFrom, StringComparison.Ordinal);
                if (found < 0)
                    break;

                int levelIndex = ResolveMoonCatalogueLevelIndex(__instance, index);

                string marker = $"{MarkerPrefix}{levelIndex}{MarkerSuffix}";
                int insertAt = found + "[planetTime]".Length;
                modifiedDisplayText = modifiedDisplayText.Insert(insertAt, marker);
                searchFrom = insertAt + marker.Length;
                index++;
            }
        }

        [HarmonyPostfix]
        private static void Postfix(ref string __result, TerminalNode node)
        {
            if (string.IsNullOrEmpty(__result))
                return;

            ReplaceMoonListMarkers(ref __result);
            AppendPlanetInfoContract(ref __result, node);
        }

        private static void ReplaceMoonListMarkers(ref string text)
        {
            while (true)
            {
                int start = text.IndexOf(MarkerPrefix, StringComparison.Ordinal);
                if (start < 0)
                    break;

                int idStart = start + MarkerPrefix.Length;
                int end = text.IndexOf(MarkerSuffix, idStart, StringComparison.Ordinal);
                if (end < 0)
                    break;

                string idText = text.Substring(idStart, end - idStart);
                string marker = text.Substring(start, end - start + MarkerSuffix.Length);
                string displayName = int.TryParse(idText, out int levelIndex)
                    ? MoonContractState.GetDisplayNameForLevel(levelIndex)
                    : MoonContractCatalog.Get(MoonContractType.None).DisplayName;

                text = text.Replace(marker, $" ({displayName})");
            }
        }

        private static int ResolveMoonCatalogueLevelIndex(Terminal terminal, int catalogueIndex)
        {
            SelectableLevel level = null;
            if (terminal?.moonsCatalogueList != null
                && catalogueIndex >= 0
                && catalogueIndex < terminal.moonsCatalogueList.Length)
            {
                level = terminal.moonsCatalogueList[catalogueIndex];
            }

            var levels = StartOfRound.Instance?.levels;
            if (level != null && levels != null)
            {
                for (int i = 0; i < levels.Length; i++)
                {
                    if (ReferenceEquals(levels[i], level))
                        return i;
                }
            }

            return catalogueIndex;
        }

        private static void AppendPlanetInfoContract(ref string text, TerminalNode node)
        {
            if (node == null || node.displayPlanetInfo < 0)
                return;

            if (text.IndexOf("Contract:", StringComparison.OrdinalIgnoreCase) >= 0)
                return;

            string displayName = MoonContractState.GetDisplayNameForLevel(node.displayPlanetInfo);
            text += $"\nContract: {displayName}\n";
        }
    }

    /// <summary>Retires the escalation entities that <c>ShipLeave_Postfix</c> deliberately left
    /// standing (#540).
    ///
    /// <para>Vanilla reaches this the same way it always did: the ship-leave animation event calls
    /// <c>ElevatorAnimationEvents.ElevatorFullyRunning</c>, which calls
    /// <c>RoundManager.DetectElevatorIsRunning</c>, whose coroutine waits 1.5s and then runs
    /// <c>UnloadSceneObjectsEarly</c> to despawn every <c>EnemyAI</c> on the map. Escalation
    /// entities are all <c>EnemyAI</c> spawned through <c>SpawnEnemyGameObject</c>, so vanilla
    /// already collects them and this postfix only has to retire the props vanilla ignores - the
    /// Blacksite helicopter, the mission drive, the ritual fire - and clear the registries.</para>
    ///
    /// <para><c>UnloadSceneObjectsEarly</c> is server-only, so this never fires on a client; the
    /// <c>EndOfGameClientRpc</c> reset below is what drains a client, and it is also the net if the
    /// sweep never runs at all (host disconnect, aborted departure).</para></summary>
    [HarmonyPatch(typeof(RoundManager), "UnloadSceneObjectsEarly")]
    internal static class MoonContractEscalationDepartureSweepPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            MoonEscalationState.CompleteDeferredTeardown("vanilla end-of-round sweep");
        }
    }

    [HarmonyPatch(typeof(StartOfRound), "EndOfGameClientRpc")]
    internal static class MoonContractEndOfRoundPatch
    {
        [HarmonyPrefix]
        private static void Prefix(StartOfRound __instance, int bodiesInsured, int connectedPlayersOnServer)
        {
            ContractHUDManager.Instance?.Hide(immediate: true);
            ShadowRaidContract.RemoveReturnedDrillsFromShip("end game");
            MoonContractRoundEndState.CaptureCurrentOutcomeIfMissing("end game rpc");
            int totalPlayers = Mathf.Max(1, connectedPlayersOnServer + 1);
            int playersDead = __instance != null
                ? Mathf.Max(0, totalPlayers - __instance.livingPlayers)
                : 0;
            MoonContractRoundEndState.CaptureCrewLosses(playersDead, bodiesInsured, totalPlayers, "end game rpc");
            MoonContractRoundEndState.ApplyEndOfRoundEffects();
            MoonContractRoundStats.CaptureEndOfRound(playersDead, bodiesInsured, totalPlayers);
            MoonContractState.ResetRunState();
        }
    }

    [HarmonyPatch(typeof(StartOfRound), "ResetShip")]
    internal static class QuotaOverhaulResetShipPatch
    {
        [HarmonyPostfix]
        private static void Postfix(StartOfRound __instance)
        {
            QuotaOverhaulRules.InitializeNewRun(__instance, "ship reset");
        }
    }

    [HarmonyPatch]
    internal static class QuotaOverhaulPlayerCountPatch
    {
        [HarmonyPatch(typeof(StartOfRound), "Start")]
        [HarmonyPostfix]
        private static void Start_Postfix(StartOfRound __instance)
        {
            QuotaOverhaulRules.EnsureSaveStateLoaded(__instance);
            QuotaOverhaulRules.RecordCurrentPlayerCountForFirstQuota();
        }

        [HarmonyPatch(typeof(StartOfRound), "OnClientConnect")]
        [HarmonyPrefix]
        private static void OnClientConnect_Prefix(StartOfRound __instance)
        {
            if (__instance == null)
                return;

            QuotaOverhaulRules.RecordCurrentPlayerCountForFirstQuota(
                Mathf.Max(1, __instance.connectedPlayersAmount + 2),
                "client connect");
        }

        [HarmonyPatch(typeof(StartOfRound), "OnClientDisconnect")]
        [HarmonyPostfix]
        private static void OnClientDisconnect_Postfix()
        {
            QuotaOverhaulRules.RecordCurrentPlayerCountForFirstQuota();
            QuotaOverhaulRules.RecordCurrentPlayerCountForMoon();
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGame))]
        [HarmonyPostfix]
        private static void StartGame_Postfix()
        {
            QuotaOverhaulRules.RecordCurrentPlayerCountForMoon();
        }
    }

    [HarmonyPatch(typeof(TimeOfDay), nameof(TimeOfDay.SetNewProfitQuota))]
    internal static class QuotaOverhaulSetNewProfitQuotaPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Prefix(TimeOfDay __instance)
        {
            QuotaOverhaulRules.PrepareNextBaseQuotaAfterCompletion(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(TimeOfDay __instance)
        {
            QuotaOverhaulRules.ApplyPreparedRolloverQuota(__instance);
        }
    }

    [HarmonyPatch(typeof(TimeOfDay), nameof(TimeOfDay.SyncNewProfitQuotaClientRpc))]
    internal static class QuotaOverhaulSyncNewProfitQuotaPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Prefix(ref int newProfitQuota)
        {
            QuotaOverhaulRules.OverrideSyncedRolloverQuota(ref newProfitQuota);
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.FillEndGameStats))]
    internal static class MoonContractPrePerformanceReportPatch
    {
        private const string CoronerPluginGuid = "com.elitemastereric.coroner";

        [HarmonyPrefix]
        private static void Prefix(HUDManager __instance)
        {
            MoonContractUpgradesXpUiDelayPatch.RetryApplyIfNeeded();
            MoonContractRoundEndState.CaptureCurrentOutcomeIfMissing("fill endgame stats");
            MoonContractRoundEndState.ApplyEndOfRoundEffects();
            MoonContractRoundEndState.BeginPerformanceReportDelayIfNeeded(__instance, "fill endgame stats prefix");
        }

        // Coroner rewrites the same playerNotesText slots this report writes, so the snapshot
        // below is only worth anything once Coroner has had its turn. Postfix order between two
        // mods is otherwise arbitrary, and on the losing order the cause of death is captured
        // before it exists and the report shows our note alone.
        [HarmonyPostfix]
        [HarmonyAfter(CoronerPluginGuid)]
        private static void Postfix(HUDManager __instance)
        {
            ContractPerformanceReportUi.CaptureForeignPlayerNotes(__instance);
            MoonContractRoundEndState.QueuePerformanceReportApply(__instance);
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayDaysLeft))]
    internal static class MoonContractDaysLeftDelayPatch
    {
        private static Coroutine _delayCoroutine;
        private static bool _replaying;
        private static int _queuedDaysLeft;

        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(HUDManager __instance, int daysLeft)
        {
            if (_replaying
                || __instance == null
                || daysLeft < 0
                || !ContractPerformanceReportUi.ShouldDelayDaysLeftPopup(__instance))
            {
                return true;
            }

            _queuedDaysLeft = daysLeft;
            if (_delayCoroutine == null)
                _delayCoroutine = __instance.StartCoroutine(ReplayWhenClear(__instance));

            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts.ReportDiag] Delaying vanilla days-left popup until after performance report/XP: " +
                $"daysLeft={daysLeft}.");
            return false;
        }

        private static IEnumerator ReplayWhenClear(HUDManager hud)
        {
            while (hud != null
                && (ContractPerformanceReportUi.ShouldDelayDaysLeftPopup(hud)
                    || hud.displayingNewQuota))
            {
                yield return null;
            }

            yield return new WaitForSeconds(0.15f);

            if (hud != null)
            {
                _replaying = true;
                try
                {
                    ContractsBootstrap.Log?.LogInfo(
                        "[MoonContracts.ReportDiag] Replaying delayed vanilla days-left popup: " +
                        $"daysLeft={_queuedDaysLeft}.");
                    ContractPerformanceReportUi.HoldDaysLeftPopupSequence(hud);
                    hud.DisplayDaysLeft(_queuedDaysLeft);
                }
                finally
                {
                    _replaying = false;
                }
            }

            _delayCoroutine = null;
        }
    }

    internal static class MoonContractUpgradesXpUiDelayPatch
    {
        private static MethodInfo _showRoundXpMethod;
        private static MethodInfo _markPresentationWindowReadyMethod;
        private static PropertyInfo _isPresentationActiveProperty;
        private static Coroutine _delayCoroutine;
        private static HUDManager _queuedHud;
        private static object _queuedLog;
        private static bool _replaying;

        private static Harmony _harmony;

        internal static bool IsApplied => _showRoundXpMethod != null;

        internal static bool HasQueuedReplayFor(HUDManager hud)
        {
            return hud != null && _delayCoroutine != null && _queuedHud == hud;
        }

        // The initial Apply runs during this plugin's Awake, which can precede
        // the Y4NGZUpgrades assembly load (it depends on us, so it initializes
        // later). Retried at round end, by which point the type is resolvable.
        internal static void RetryApplyIfNeeded()
        {
            if (!IsApplied)
                Apply(_harmony);
        }

        internal static void Apply(Harmony harmony)
        {
            harmony = harmony ?? _harmony;
            if (harmony == null || IsApplied)
                return;

            _harmony = harmony;
            _showRoundXpMethod = AccessTools.Method("Y4NGZUpgrades.ProgressionXpBarUi:ShowRoundXp");
            if (_showRoundXpMethod == null)
            {
                ContractsBootstrap.Log?.LogDebug("[MoonContracts.ReportDiag] Y4NGZUpgrades ShowRoundXp not found; direct XP UI delay patch skipped.");
                return;
            }

            _isPresentationActiveProperty = _showRoundXpMethod.DeclaringType?.GetProperty(
                "IsPresentationActive",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            _markPresentationWindowReadyMethod = _showRoundXpMethod.DeclaringType?.GetMethod(
                "MarkPresentationWindowReady",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(HUDManager) },
                null);

            var prefix = AccessTools.Method(typeof(MoonContractUpgradesXpUiDelayPatch), nameof(Prefix));
            harmony.Patch(_showRoundXpMethod, prefix: new HarmonyMethod(prefix) { priority = Priority.First });
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.ReportDiag] Patched Y4NGZUpgrades ProgressionXpBarUi:ShowRoundXp for performance report sequencing.");
        }

        private static bool Prefix(HUDManager hud, object log)
        {
            ContractPerformanceReportUi.XpPopupGateSnapshot gate =
                ContractPerformanceReportUi.GetXpPopupGateSnapshot(hud);
            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts.ReportDiag] Y4NGZUpgrades XP/token gate: " +
                $"replaying={_replaying}, hudPresent={hud != null}, logPresent={log != null}, " +
                gate.FormatForLog() + ".");

            if (_replaying
                || hud == null
                || !gate.ShouldDelay)
            {
                return true;
            }

            _queuedHud = hud;
            _queuedLog = log;
            bool alreadyQueued = _delayCoroutine != null;
            if (_delayCoroutine == null)
                _delayCoroutine = hud.StartCoroutine(ReplayWhenReportClear(hud));

            ContractsBootstrap.Log?.LogInfo(
                alreadyQueued
                    ? "[MoonContracts.ReportDiag] Coalesced duplicate delayed Y4NGZUpgrades XP/token UI request."
                    : "[MoonContracts.ReportDiag] Delaying Y4NGZUpgrades XP/token UI until after performance report.");
            return false;
        }

        private static IEnumerator ReplayWhenReportClear(HUDManager hud)
        {
            yield return ContractPerformanceReportUi.WaitForPerformanceReportXpReplayClear(hud, "Y4NGZUpgrades");
            yield return new WaitForSeconds(0.05f);

            if (hud != null && _showRoundXpMethod != null)
            {
                ContractPerformanceReportUi.BeginXpPopupSequence(hud, "Y4NGZUpgrades", _queuedLog);
                yield return ContractPerformanceReportUi.WaitForXpPopupEntrance(hud);
                MarkUpgradesPresentationWindowReady(hud);
                _replaying = true;
                try
                {
                    ContractsBootstrap.Log?.LogInfo("[MoonContracts.ReportDiag] Replaying delayed Y4NGZUpgrades XP/token UI.");
                    _showRoundXpMethod.Invoke(null, new[] { hud, _queuedLog });
                }
                catch (Exception ex)
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts.ReportDiag] Failed replaying Y4NGZUpgrades XP/token UI: {ex}");
                }
                finally
                {
                    _replaying = false;
                }

                yield return ContractPerformanceReportUi.WaitForXpPopupSequence(hud, IsUpgradesPresentationActive);
                yield return ContractPerformanceReportUi.EndXpPopupSequence(hud);
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.ReportDiag] Delayed Y4NGZUpgrades XP/token UI sequence finished.");
            }

            _queuedHud = null;
            _queuedLog = null;
            _delayCoroutine = null;
        }

        private static void MarkUpgradesPresentationWindowReady(HUDManager hud)
        {
            if (_markPresentationWindowReadyMethod == null
                || !ContractPerformanceReportUi.IsXpPopupEntranceReady(hud))
            {
                return;
            }

            try
            {
                _markPresentationWindowReadyMethod.Invoke(null, new object[] { hud });
            }
            catch
            {
            }
        }

        private static bool IsUpgradesPresentationActive()
        {
            if (_isPresentationActiveProperty == null)
                return false;

            try
            {
                return _isPresentationActiveProperty.GetValue(null, null) is bool active && active;
            }
            catch
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.SetPlayerLevel))]
    internal static class MoonContractPlayerLevelDelayPatch
    {
        private static Coroutine _delayCoroutine;
        private static bool _replaying;
        private static bool _queuedIsDead;
        private static bool _queuedMostProfitable;
        private static bool _queuedAllPlayersDead;

        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(new[] { "com.y4ngz.upgrades" })]
        private static bool Prefix(HUDManager __instance, bool isDead, bool mostProfitable, bool allPlayersDead)
        {
            ContractPerformanceReportUi.XpPopupGateSnapshot gate =
                ContractPerformanceReportUi.GetXpPopupGateSnapshot(__instance);
            bool upgradesPatchApplied = MoonContractUpgradesXpUiDelayPatch.IsApplied;
            bool upgradesReplayQueued = MoonContractUpgradesXpUiDelayPatch.HasQueuedReplayFor(__instance);
            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts.ReportDiag] Vanilla XP gate: " +
                $"replaying={_replaying}, hudPresent={__instance != null}, " +
                $"upgradesPatchApplied={upgradesPatchApplied}, upgradesReplayQueued={upgradesReplayQueued}, " +
                $"isDead={isDead}, mostProfitable={mostProfitable}, allPlayersDead={allPlayersDead}, " +
                gate.FormatForLog() + ".");

            if (_replaying
                || __instance == null
                || !gate.ShouldDelay)
            {
                return true;
            }

            if (upgradesPatchApplied)
            {
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.ReportDiag] Vanilla XP delay yielded; Y4NGZUpgrades ShowRoundXp owns XP replay.");
                return true;
            }

            if (upgradesReplayQueued)
            {
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.ReportDiag] Vanilla XP replay skipped; Y4NGZUpgrades XP/token UI replay is already queued.");
                return false;
            }

            _queuedIsDead = isDead;
            _queuedMostProfitable = mostProfitable;
            _queuedAllPlayersDead = allPlayersDead;

            if (_delayCoroutine == null)
                _delayCoroutine = __instance.StartCoroutine(ReplayWhenReportClear(__instance));

            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts.ReportDiag] Delaying vanilla XP popup until after performance report: " +
                $"isDead={isDead}, mostProfitable={mostProfitable}, allPlayersDead={allPlayersDead}.");
            return false;
        }

        private static IEnumerator ReplayWhenReportClear(HUDManager hud)
        {
            yield return ContractPerformanceReportUi.WaitForPerformanceReportXpReplayClear(hud, "vanilla");
            yield return new WaitForSeconds(0.05f);

            if (hud != null)
            {
                ContractPerformanceReportUi.BeginXpPopupSequence(
                    hud,
                    "vanilla",
                    _queuedIsDead,
                    _queuedMostProfitable,
                    _queuedAllPlayersDead);
                yield return ContractPerformanceReportUi.WaitForXpPopupEntrance(hud);
                _replaying = true;
                try
                {
                    ContractsBootstrap.Log?.LogInfo(
                        "[MoonContracts.ReportDiag] Replaying delayed vanilla XP popup: " +
                        $"isDead={_queuedIsDead}, mostProfitable={_queuedMostProfitable}, allPlayersDead={_queuedAllPlayersDead}.");
                    hud.SetPlayerLevel(_queuedIsDead, _queuedMostProfitable, _queuedAllPlayersDead);
                }
                finally
                {
                    _replaying = false;
                }

                yield return ContractPerformanceReportUi.WaitForXpPopupSequence(hud);
                yield return ContractPerformanceReportUi.EndXpPopupSequence(hud);
                ContractsBootstrap.Log?.LogInfo("[MoonContracts.ReportDiag] Delayed vanilla XP popup sequence finished.");
            }

            _delayCoroutine = null;
        }
    }

    [HarmonyPatch(typeof(Animator), nameof(Animator.SetTrigger), new[] { typeof(string) })]
    internal static class MoonContractPenaltyAnimationPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Animator __instance, string name)
        {
            if (name == "displayPenalty"
                && HUDManager.Instance != null
                && __instance == HUDManager.Instance.endgameStatsAnimator
                && MoonContractRoundEndState.ShouldMergeWithPenaltyPopup())
            {
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Vanilla penalty popup allowed; merged contract report will overlay if ApplyPenalty completes.");
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.ApplyPenalty))]
    internal static class MoonContractMergedPenaltyPatch
    {
        private sealed class PenaltyPatchState
        {
            internal bool Merge;
            internal int CreditsBefore;
        }

        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Prefix(int playersDead, out PenaltyPatchState __state)
        {
            var terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
            __state = new PenaltyPatchState
            {
                Merge = MoonContractRoundEndState.ShouldMergeWithPenaltyPopup(playersDead),
                CreditsBefore = terminal != null ? terminal.groupCredits : 0,
            };

            if (__state.Merge)
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Captured pre-penalty credits for merged contract/fines report.");
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance, int playersDead, int bodiesInsured, PenaltyPatchState __state)
        {
            if (__state == null || !__state.Merge)
                return;

            var terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
            int creditsAfter = terminal != null ? terminal.groupCredits : __state.CreditsBefore;
            string penaltyAddition = __instance?.statsUIElements?.penaltyAddition?.text
                ?? $"{playersDead} casualties";
            string penaltyTotal = __instance?.statsUIElements?.penaltyTotal?.text
                ?? $"DUE: ${Mathf.Max(0, __state.CreditsBefore - creditsAfter)}";

            ContractsBootstrap.Log?.LogInfo("[MoonContracts] ApplyPenalty completed; queueing merged contract/fines report.");
            MoonContractRoundEndState.QueueMergedPenaltyNotification(
                __instance,
                playersDead,
                bodiesInsured,
                __state.CreditsBefore,
                creditsAfter,
                penaltyAddition,
                penaltyTotal);
        }
    }

    [HarmonyPatch(typeof(StartOfRound), "AllPlayersHaveRevivedClientRpc")]
    internal static class MoonContractShipNotificationPatch
    {
        [HarmonyPostfix]
        private static void Postfix(StartOfRound __instance)
        {
            MoonContractRoundEndState.QueueShipNotification(__instance);
        }
    }

    [HarmonyPatch(typeof(ItemDropship), "OpenShipDoorsOnServer")]
    internal static class SurveyDropshipOpenPatch
    {
        [HarmonyPrefix]
        private static void Prefix(ItemDropship __instance)
        {
            try
            {
                ShadowRaidContract.PrepareDropshipDoorOpen(__instance);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogError($"[MoonContracts] Dropship door-open preparation failed: {e}");
            }
        }

        [HarmonyPostfix]
        private static void Postfix(ItemDropship __instance)
        {
            try
            {
                MoonContractState.TrySpawnSurveyDronesFromDropship(__instance);
                ShadowRaidContract.TrySpawnDrillFromDropship(__instance);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogError($"[MoonContracts] Survey dropship spawn failed: {e}");
            }
        }
    }

    [HarmonyPatch]
    internal static class MoonsPlusContractLabelPatch
    {
        private const string TerminalStuffAssemblyName = "darmuhsTerminalStuff";
        private const string MoonsPlusTypeName = "TerminalStuff.MoonsTweaks.MoonsPlus";
        private const string MoonInfoTypeName = "TerminalStuff.MoonsTweaks.MoonInfo";

        private static readonly string[] KnownSuffixes =
        {
            "None",
            "Salvage",
            "Defusal",
            "Extraction",
            "Evidence Run",
            "Whistleblower",
            "Blackout Audit",
            "Containment Breach",
            "Survey",
            "Shadow Raid",
            "Defuse",
            "Blacksite",
            "Dead Drop"
        };

        private static Type _moonInfoType;
        private static Type _moonsPlusType;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var asm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == TerminalStuffAssemblyName);
            if (asm == null)
                yield break;

            _moonsPlusType = asm.GetType(MoonsPlusTypeName);
            _moonInfoType = asm.GetType(MoonInfoTypeName);
            var setup = _moonsPlusType?.GetMethod(
                "SetupBetterMenu",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            if (setup == null || _moonInfoType == null)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.MoonsPlus] Reflection targets not found; skipping MoonsPlus labels.");
                yield break;
            }

            ContractsBootstrap.Log?.LogInfo("[MoonContracts.MoonsPlus] Patching MoonsPlus.SetupBetterMenu for contract labels.");
            yield return setup;
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            try
            {
                if (_moonsPlusType == null || _moonInfoType == null)
                    return;

                MoonContractState.RefreshAssignments("moons plus labels");

                var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
                int rewritten = 0;

                foreach (var field in _moonsPlusType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                {
                    object value = SafeGetValue(field, null);
                    rewritten += VisitForMoonInfo(value, visited, depth: 0);
                }

                if (rewritten > 0)
                    ContractsBootstrap.Log?.LogInfo($"[MoonContracts.MoonsPlus] Added contract labels to {rewritten} moon row(s).");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.MoonsPlus] Failed to decorate MoonsPlus labels: {e.Message}");
            }
        }

        private static int VisitForMoonInfo(object value, HashSet<object> visited, int depth)
        {
            if (value == null || depth > 5)
                return 0;

            Type type = value.GetType();
            if (type == typeof(string) || type.IsPrimitive || type.IsEnum)
                return 0;

            if (!visited.Add(value))
                return 0;

            if (_moonInfoType.IsInstanceOfType(value))
                return RewriteMoonInfo(value) ? 1 : 0;

            int rewritten = 0;

            if (value is IEnumerable enumerable)
            {
                int count = 0;
                foreach (var item in enumerable)
                {
                    rewritten += VisitForMoonInfo(item, visited, depth + 1);
                    if (++count > 512)
                        break;
                }
                return rewritten;
            }

            if (!ShouldInspectType(type))
                return 0;

            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                rewritten += VisitForMoonInfo(SafeGetValue(field, value), visited, depth + 1);
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length != 0)
                    continue;

                rewritten += VisitForMoonInfo(SafeGetValue(property, value), visited, depth + 1);
            }

            return rewritten;
        }

        private static bool RewriteMoonInfo(object moonInfo)
        {
            var level = FindSelectableLevel(moonInfo);
            if (level == null)
                return false;

            string suffix = MoonContractState.GetDisplayNameForLevel(level);
            bool rewritten = false;

            foreach (var menuItem in FindMenuItems(moonInfo))
            {
                rewritten |= RewriteNameProperty(menuItem, suffix);
            }

            rewritten |= RewriteNameProperty(moonInfo, suffix);
            return rewritten;
        }

        private static SelectableLevel FindSelectableLevel(object instance)
        {
            Type type = instance.GetType();

            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (typeof(SelectableLevel).IsAssignableFrom(field.FieldType))
                {
                    var level = SafeGetValue(field, instance) as SelectableLevel;
                    if (level != null)
                        return level;
                }
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length != 0)
                    continue;
                if (!typeof(SelectableLevel).IsAssignableFrom(property.PropertyType))
                    continue;

                var level = SafeGetValue(property, instance) as SelectableLevel;
                if (level != null)
                    return level;
            }

            return null;
        }

        private static IEnumerable<object> FindMenuItems(object moonInfo)
        {
            Type type = moonInfo.GetType();

            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                object value = SafeGetValue(field, moonInfo);
                if (HasWritableName(value))
                    yield return value;
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length != 0)
                    continue;

                object value = SafeGetValue(property, moonInfo);
                if (HasWritableName(value))
                    yield return value;
            }
        }

        private static bool RewriteNameProperty(object instance, string suffix)
        {
            if (instance == null)
                return false;

            var property = FindWritableStringProperty(instance.GetType(), "Name");
            if (property == null)
                return false;

            string current = SafeGetValue(property, instance) as string;
            if (string.IsNullOrWhiteSpace(current))
                return false;

            string updated = $"{StripKnownContractSuffix(current)} ({suffix})";
            if (current == updated)
                return false;

            try
            {
                property.SetValue(instance, updated);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string StripKnownContractSuffix(string value)
        {
            string result = value.TrimEnd();
            foreach (string suffix in KnownSuffixes)
            {
                string marker = " (" + suffix + ")";
                if (result.EndsWith(marker, StringComparison.OrdinalIgnoreCase))
                    return result.Substring(0, result.Length - marker.Length).TrimEnd();
            }
            return result;
        }

        private static bool HasWritableName(object instance)
        {
            return instance != null && FindWritableStringProperty(instance.GetType(), "Name") != null;
        }

        private static PropertyInfo FindWritableStringProperty(Type searchType, string name)
        {
            var currentType = searchType;
            while (currentType != null && currentType != typeof(object))
            {
                var property = currentType.GetProperty(
                    name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (property != null && property.CanRead && property.CanWrite
                    && property.PropertyType == typeof(string)
                    && property.GetIndexParameters().Length == 0)
                    return property;

                currentType = currentType.BaseType;
            }
            return null;
        }

        private static bool ShouldInspectType(Type type)
        {
            string fullName = type.FullName ?? string.Empty;
            return fullName.StartsWith("TerminalStuff.", StringComparison.Ordinal)
                || fullName.StartsWith("OpenLib.", StringComparison.Ordinal)
                || fullName.StartsWith("System.Collections.Generic.List", StringComparison.Ordinal);
        }

        private static object SafeGetValue(FieldInfo field, object instance)
        {
            try
            {
                return field.GetValue(instance);
            }
            catch
            {
                return null;
            }
        }

        private static object SafeGetValue(PropertyInfo property, object instance)
        {
            try
            {
                return property.GetValue(instance);
            }
            catch
            {
                return null;
            }
        }

        private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
        {
            internal static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();

            public new bool Equals(object x, object y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(object obj)
            {
                return obj == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            }
        }
    }

    [HarmonyPatch(typeof(RoundManager), "Update")]
    internal static class MoonContractRuntimePatch
    {
        /// <summary>Diagnostic timing for the 2026-07-31 investigation: profiler hitch lines show
        /// a single ~25 ms RoundManager.Update call about once per second, but method-level data
        /// cannot say whether this chain owns it. When one postfix pass exceeds this threshold,
        /// the per-step breakdown below names the owner — or exonerates the chain entirely.</summary>
        private const double SlowPassLogThresholdMilliseconds = 5.0;
        /// <summary>Rate limit so a persistently slow step reports, not spams.</summary>
        private const float SlowPassLogIntervalSeconds = 5f;
        /// <summary>Steps under this are noise and stay out of the reported line.</summary>
        private const double StepReportThresholdMilliseconds = 0.5;

        private static readonly string[] StepNames =
        {
            "MoonContractState.UpdateActiveContractMechanics",
            "MoonEscalationState.UpdateRuntime",
            "CodeRebirthCrashedShipObjectiveState.UpdateRuntime",
            "ShipPowerEscalationObjectiveState.UpdateRuntime",
            "BlacksiteMonsterTargeting.UpdateRuntime",
            "InteriorInjectionService.UpdateRuntime",
            "ShadowRaidContract.UpdateRuntime",
            "MoonContractRoundStats.UpdateRuntime",
            "AuthoredPlacementRoundReport.FlushHostIfReady",
        };

        // Sized from StepNames so adding a step cannot silently desync the two.
        private static readonly double[] StepMilliseconds = new double[StepNames.Length];
        private static float _nextSlowPassLogAt;
        private static bool _patchOwnersLogged;

        [HarmonyPostfix]
        private static void Postfix()
        {
            LogRoundManagerUpdatePatchOwnersOnce();

            long passStart = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                // Execution order and failure semantics are unchanged from the untimed version:
                // the steps run in the same sequence inside one try, so a throwing step still
                // skips the rest of the pass and logs the same error.
                long t0 = passStart;
                MoonContractState.UpdateActiveContractMechanics();
                t0 = MarkStep(0, t0);
                MoonEscalationState.UpdateRuntime();
                t0 = MarkStep(1, t0);
                CodeRebirthCrashedShipObjectiveState.UpdateRuntime();
                t0 = MarkStep(2, t0);
                ShipPowerEscalationObjectiveState.UpdateRuntime();
                t0 = MarkStep(3, t0);
                BlacksiteMonsterTargeting.UpdateRuntime();
                t0 = MarkStep(4, t0);
                InteriorInjectionService.UpdateRuntime();
                t0 = MarkStep(5, t0);
                // #393: InteriorSupportSpawner.UpdateRuntime moved out with the spawner and
                // now runs from LethalCCTV's own RoundManager.Update postfix, so it is no
                // longer one of this chain's timed steps.
                ShadowRaidContract.UpdateRuntime();
                t0 = MarkStep(6, t0);
                MoonContractRoundStats.UpdateRuntime();
                t0 = MarkStep(7, t0);
                AuthoredPlacementRoundReport.FlushHostIfReady();
                MarkStep(8, t0);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogError($"[MoonContracts] Runtime contract update failed: {e}");
            }

            ReportIfSlow(ToMilliseconds(System.Diagnostics.Stopwatch.GetTimestamp() - passStart));
        }

        private static long MarkStep(int index, long stepStart)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            StepMilliseconds[index] = ToMilliseconds(now - stepStart);
            return now;
        }

        private static double ToMilliseconds(long ticks)
        {
            return ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        private static void ReportIfSlow(double passMilliseconds)
        {
            if (passMilliseconds < SlowPassLogThresholdMilliseconds
                || Time.unscaledTime < _nextSlowPassLogAt)
            {
                ClearStepTimes();
                return;
            }

            _nextSlowPassLogAt = Time.unscaledTime + SlowPassLogIntervalSeconds;

            var line = new System.Text.StringBuilder(256);
            line.Append("[MoonContracts.Timing] Slow contract runtime pass ");
            line.Append(passMilliseconds.ToString("0.00"));
            line.Append("ms:");
            for (int i = 0; i < StepMilliseconds.Length; i++)
            {
                if (StepMilliseconds[i] < StepReportThresholdMilliseconds)
                    continue;
                line.Append(' ');
                line.Append(StepNames[i]);
                line.Append('=');
                line.Append(StepMilliseconds[i].ToString("0.00"));
                line.Append("ms");
                // #503: the contract mechanics step owns a whole chain of its own, so when it
                // is the reported step its nested breakdown is inlined right behind it.
                if (i == 0)
                {
                    line.Append(" [");
                    MoonContractState.AppendMechanicsBreakdown(line, StepReportThresholdMilliseconds);
                    line.Append(" ]");
                }
            }

            ContractsBootstrap.Log?.LogWarning(line.ToString());
            ClearStepTimes();
        }

        private static void ClearStepTimes()
        {
            for (int i = 0; i < StepMilliseconds.Length; i++)
                StepMilliseconds[i] = 0.0;
            MoonContractState.ClearMechanicsStepTimes();
        }

        /// <summary>One-time census of every Harmony patch attached to RoundManager.Update. If a
        /// slow pass never reports while the profiler still shows ~25 ms RoundManager.Update
        /// calls, the stall belongs to vanilla or to one of the owners named here.</summary>
        private static void LogRoundManagerUpdatePatchOwnersOnce()
        {
            if (_patchOwnersLogged)
                return;

            _patchOwnersLogged = true;
            try
            {
                MethodBase update = AccessTools.Method(typeof(RoundManager), "Update");
                Patches patches = update != null ? Harmony.GetPatchInfo(update) : null;
                if (patches == null)
                {
                    ContractsBootstrap.Log?.LogInfo("[MoonContracts.Timing] No Harmony patch info for RoundManager.Update.");
                    return;
                }

                string owners =
                    "prefixes[" + string.Join(", ", patches.Prefixes.Select(p => p.owner)) + "] " +
                    "postfixes[" + string.Join(", ", patches.Postfixes.Select(p => p.owner)) + "] " +
                    "transpilers[" + string.Join(", ", patches.Transpilers.Select(p => p.owner)) + "]";
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Timing] RoundManager.Update patch owners: {owners}");
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Timing] Patch owner census failed: {e.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.HitEnemy))]
    internal static class MoonContractEnemyHitStatsPatch
    {
        [HarmonyPostfix]
        private static void Postfix(EnemyAI __instance, PlayerControllerB playerWhoHit)
        {
            try
            {
                MoonContractRoundStats.RecordEnemyHit(__instance, playerWhoHit);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.ReportStats] Enemy hit stat capture failed: {e.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.KillEnemy))]
    internal static class MoonContractEnemyKillStatsPatch
    {
        [HarmonyPostfix]
        private static void Postfix(EnemyAI __instance)
        {
            try
            {
                MoonContractRoundStats.NotifyEnemyKilled(__instance);
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.ReportStats] Enemy kill stat capture failed: {e.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(RoundManager), "Update")]
    internal static class WhistleblowerEnemySpawnPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            try
            {
                if (MoonContractState.GetCurrentContract() != MoonContractType.Whistleblower)
                    return;
                MoonContractState.EnsureWhistleblowerTarget();
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogError($"[MoonContracts] Whistleblower NPC spawn patch failed: {e}");
            }
        }
    }

    [HarmonyPatch]
    internal static class WhistleblowerEnemySpawnGuardPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(RoundManager),
                "SpawnEnemyGameObject",
                new[] { typeof(Vector3), typeof(float), typeof(int), typeof(EnemyType) });
        }

        private static bool Prefix(EnemyType enemyType, ref NetworkObjectReference __result)
        {
            if (MoonContractState.ShouldAllowWhistleblowerSpawn(enemyType))
                return true;

            __result = default;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class WhistleblowerEnemyIndexSpawnGuardPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo method = AccessTools.Method(
                typeof(RoundManager),
                "SpawnEnemyGameObject",
                new[] { typeof(Vector3), typeof(float), typeof(int) });

            if (method != null)
                yield return method;
            else
                ContractsBootstrap.Log?.LogWarning("[MoonContracts] Could not find RoundManager.SpawnEnemyGameObject(Vector3,float,int); Whistleblower index spawn guard was not patched.");
        }

        private static bool Prefix(RoundManager __instance, int enemyIndex)
        {
            EnemyType enemyType = MoonContractState.ResolveLevelEnemyType(__instance, enemyIndex);
            return MoonContractState.ShouldAllowWhistleblowerSpawn(enemyType);
        }
    }
}
