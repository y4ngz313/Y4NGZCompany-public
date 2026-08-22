// Patches.cs — LGUMonitorTakeover
// Harmony patches:
//   1. TimeOfDay.SetNewProfitQuota  → set quota-complete flag (host/server only)
//   2. StartOfRound.SetShipReadyToLand → trigger takeover if flag is set
//   3. GameNetworkManager.Disconnect, StartOfRound.ShipLeave, ShipLeaveAutomatically
//      → emergency safety restore so HUD/lights are never permanently broken

using HarmonyLib;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal static class Patches
    {
        // ── Patch 1a: Quota completion — server / host only ───────────────────
        // TimeOfDay.SetNewProfitQuota() runs only on the server inside EndOfGame.
        // It immediately sends SyncNewProfitQuotaClientRpc to all clients (patch 1b).
        // We also set the flag here so the host itself is covered.
        [HarmonyPatch(typeof(TimeOfDay), "SetNewProfitQuota")]
        [HarmonyPostfix]
        static void OnSetNewProfitQuota()
        {
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            Y4NGZCompany.Core.QuotaProgressionRegistry.OnQuotaCompleted();
#endif
            TakeoverBootstrap.QuotaJustCompleted = true;
            TakeoverBootstrap.Log.LogInfo("[LGUMonitorTakeover] Quota fulfilled (server) — takeover queued.");
            if (EndingManager.TryArmFromQuotaSync("server"))
                return;
            CheckMaskManTrigger("server");
        }

        // ── Patch 1b: Quota sync — ALL clients ────────────────────────────────
        // SyncNewProfitQuotaClientRpc is a ClientRpc called by SetNewProfitQuota.
        // It arrives on every connected client BEFORE AllPlayersHaveRevivedClientRpc
        // (Unity Netcode preserves FIFO order for reliable RPCs). Setting the flag
        // here means all clients have it set by the time SetShipReadyToLand runs.
        // This provides full multiplayer support with no custom networking code.
        [HarmonyPatch(typeof(TimeOfDay), "SyncNewProfitQuotaClientRpc")]
        [HarmonyPostfix]
        static void OnSyncNewProfitQuotaClientRpc()
        {
            TakeoverBootstrap.QuotaJustCompleted = true;
            TakeoverBootstrap.Log.LogInfo("[LGUMonitorTakeover] Quota sync received (client) — takeover queued.");
            if (EndingManager.TryArmFromQuotaSync("client"))
                return;
            CheckMaskManTrigger("client");
        }

        // Shared quota-3 check used by both the host postfix and the client-RPC
        // postfix so host and clients converge on the same MaskManPending state.
        // SetNewProfitQuota fires AFTER timesFulfilledQuota has incremented for
        // the just-completed quota, so == 3 is the value we want. If the first
        // test shows this is off-by-one in the live build, flip to == 2.
        //
        // Persistence is per-save via ES3 under the key "Y4NGZ_MaskManFired",
        // scoped to GameNetworkManager.Instance.currentSaveFileName so each save
        // file gets its own first-time trigger.
        private static void CheckMaskManTrigger(string source)
        {
            try
            {
                var tod = TimeOfDay.Instance;
                int fulfilled = tod != null ? tod.timesFulfilledQuota : -1;

                bool alreadyFired = false;
                try
                {
                    var saveName = GameNetworkManager.Instance?.currentSaveFileName;
                    if (!string.IsNullOrEmpty(saveName))
                    {
                        alreadyFired = ES3.Load<bool>("Y4NGZ_MaskManFired", saveName, defaultValue: false);
                    }
                }
                catch (System.Exception ex)
                {
                    TakeoverBootstrap.Log.LogWarning(
                        $"[LGUMonitorTakeover] Failed to read Y4NGZ_MaskManFired from save: {ex.Message}");
                }

                TakeoverBootstrap.Log.LogInfo(
                    $"[LGUMonitorTakeover] MaskMan check ({source}): timesFulfilledQuota={fulfilled} " +
                    $"alreadyFiredThisSave={alreadyFired}");

                if (tod != null && fulfilled == 3 && !alreadyFired)
                {
                    TakeoverBootstrap.MaskManPending = true;
                    TakeoverBootstrap.QuotaJustCompleted = false; // suppress normal Y4NGZ this orbit
                    TakeoverBootstrap.Log.LogInfo(
                        "[LGUMonitorTakeover] Quota 3 completed — Mask Man takeover queued (one-shot per save). " +
                        "Y4NGZ takeover suppressed for this orbit.");
                }
            }
            catch (System.Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[LGUMonitorTakeover] CheckMaskManTrigger ({source}) failed: {ex.Message}");
            }
        }

        // ── Patch 2: Orbit return → launch takeover ───────────────────────────
        // SetShipReadyToLand is private but Harmony patches it by name fine.
        // It is called on ALL clients from AllPlayersHaveRevivedClientRpc's Execute
        // stage. Patch 1b ensures the flag is set on all clients before this fires,
        // so the takeover sequence runs for every player simultaneously.
        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand")]
        [HarmonyPostfix]
        static void OnSetShipReadyToLand(StartOfRound __instance)
        {
            if (TakeoverBootstrap.CfgDumpMonitorHierarchyOnOrbit?.Value == true)
            {
                MonitorDebugger.DumpAll();
            }

            bool debugForce = false;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            debugForce = QuotaTakeoverDebugController.ConsumeQueuedSkipOrbitDelay();
#endif
            bool started = TryStartPendingTakeover(
                skipOrbitDelay: debugForce,
                debugForced: debugForce);
            if (debugForce && !started)
                QuotaUnlockAnnouncement.ClearDebugReplay();
        }

        internal static bool TryStartPendingTakeover(
            bool skipOrbitDelay = false,
            bool debugForced = false)
        {
            if (TakeoverBootstrap.FinalEndingPending || EndingManager.IsSaveArmed())
            {
                // #416: a save armed before the finale moon was de-shipped would otherwise
                // re-enter this every landing. Disarm it once and let the run continue.
                if (!FinaleRoutePolicy.IsFinaleTargetAvailable())
                {
                    EndingManager.ClearSaveFlagsForCurrentSave();
                    return false;
                }

                TakeoverBootstrap.FinalEndingPending = false;
                TakeoverBootstrap.QuotaJustCompleted = false;
                TakeoverBootstrap.MaskManPending = false;

                EndingManager.EnsureInstance();
                if (EndingManager.Instance == null)
                    return false;

                TakeoverBootstrap.Log.LogInfo("[LGUMonitorTakeover] Starting FINAL ENDING sequence.");
                EndingManager.Instance.BeginFinalOrbitSequence(skipOrbitDelay);
                return true;
            }

            if (TakeoverBootstrap.MaskManPending)
            {
                TakeoverBootstrap.MaskManPending = false;
                TakeoverManager.EnsureInstance();
                if (TakeoverManager.Instance == null)
                    return false;

                TakeoverBootstrap.Log.LogInfo("[LGUMonitorTakeover] Starting MASK MAN takeover.");
                TakeoverManager.Instance.BeginMaskManTakeover(
                    skipOrbitDelay,
                    persistCompletion: !debugForced);
                return true;
            }

            if (!TakeoverBootstrap.QuotaJustCompleted)
                return false;
            TakeoverBootstrap.QuotaJustCompleted = false;

            TakeoverManager.EnsureInstance();
            if (TakeoverManager.Instance == null)
                return false;

            TakeoverBootstrap.Log.LogInfo("[LGUMonitorTakeover] Starting takeover coroutine.");
            TakeoverManager.Instance.BeginTakeover(skipOrbitDelay);
            return true;
        }

        // ── Safety patches: restore state on disconnect / premature ship leave ─
        // These guarantee the HUD and lights are never permanently broken if the
        // takeover is interrupted mid-sequence (crash, host disconnect, fast-travel).

        [HarmonyPatch(typeof(GameNetworkManager), "Disconnect")]
        [HarmonyPostfix]
        static void OnDisconnect()
        {
            TakeoverManager.Instance?.ForceRestore("disconnect");
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            QuotaTakeoverDebugController.ResetPending();
#endif
        }

        [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
        [HarmonyPostfix]
        static void OnShipLeave()
        {
            TakeoverManager.Instance?.ForceRestore("ShipLeave");
        }

        [HarmonyPatch(typeof(StartOfRound), "ShipLeaveAutomatically")]
        [HarmonyPostfix]
        static void OnShipLeaveAutomatically()
        {
            TakeoverManager.Instance?.ForceRestore("ShipLeaveAutomatically");
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ChangeLevelServerRpc), new[] { typeof(int), typeof(int) })]
        [HarmonyPrefix]
        static bool OnChangeLevelServerRpc(int levelID)
        {
            if (!EndingManager.ShouldBlockRouteAttempt(levelID))
                return true;

            EndingManager.ShowRouteLockedMessage(levelID);
            return false;
        }

        [HarmonyPatch(typeof(Terminal), "LoadNewNodeIfAffordable")]
        [HarmonyPrefix]
        static bool OnTerminalLoadNewNodeIfAffordable(Terminal __instance, TerminalNode node)
        {
            if (node == null || node.buyRerouteToMoon == -1 || node.buyRerouteToMoon == -2)
                return true;

            if (!EndingManager.ShouldBlockRouteAttempt(node.buyRerouteToMoon))
                return true;

            __instance.useCreditsCooldown = false;
            EndingManager.ShowRouteLockedMessage(node.buyRerouteToMoon);
            return false;
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGameServerRpc))]
        [HarmonyPrefix]
        static bool OnStartGameServerRpc()
        {
            if (!EndingManager.ShouldBlockShipStart())
                return true;

            HUDManager.Instance?.DisplayTip("AUTOPILOT LOCKED", "The ship is not cleared to land anywhere else.", isWarning: true);
            return false;
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGame))]
        [HarmonyPrefix]
        static bool OnStartGame()
        {
            if (!EndingManager.ShouldBlockShipStart())
                return true;

            HUDManager.Instance?.DisplayTip("AUTOPILOT LOCKED", "The ship is not cleared to land anywhere else.", isWarning: true);
            return false;
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.EndGameServerRpc))]
        [HarmonyPrefix]
        static bool OnEndGameServerRpc()
        {
            if (!EndingManager.ShouldBlockShipDeparture())
                return true;

            HUDManager.Instance?.DisplayTip("SHIP SEALED", "The doors will not answer until the sequence ends.", isWarning: true);
            return false;
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ShipLeaveAutomatically))]
        [HarmonyPrefix]
        static bool OnShipLeaveAutomaticallyPrefix()
        {
            return !EndingManager.ShouldBlockShipDeparture();
        }

        [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.ResetSavedGameValues))]
        [HarmonyPostfix]
        static void OnResetSavedGameValues()
        {
            EndingManager.ClearSaveFlagsForCurrentSave();
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            QuotaTakeoverDebugController.ResetPending();
#endif
        }
    }
}
