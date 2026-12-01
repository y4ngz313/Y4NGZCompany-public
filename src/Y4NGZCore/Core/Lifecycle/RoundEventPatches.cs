using System;
using HarmonyLib;

namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// The vanilla patches that raise <see cref="RoundEvents"/>, one class per vanilla method.
    /// Each body only raises; which peers see an event and how often is on its
    /// <see cref="RoundEvent"/> member.
    /// </summary>
    internal static class RoundEventPatches
    {
        private static readonly (Type Patch, string Method, RoundEvent[] Events)[] Targets =
        {
            (typeof(DisconnectPatch), "GameNetworkManager.Disconnect", new[] { RoundEvent.Disconnecting, RoundEvent.Disconnected }),
            (typeof(ShipLeavePatch), "StartOfRound.ShipLeave", new[] { RoundEvent.ShipLeft }),
            (typeof(ShipLeaveAutomaticallyPatch), "StartOfRound.ShipLeaveAutomatically", new[] { RoundEvent.ShipLeftAutomatically }),
            (typeof(SetShipReadyToLandPatch), "StartOfRound.SetShipReadyToLand", new[] { RoundEvent.ShipReadyToLand }),
            (typeof(StartPatch), "StartOfRound.Start", new[] { RoundEvent.SessionStarted }),
            (typeof(ResetShipPatch), "StartOfRound.ResetShip", new[] { RoundEvent.RunReset }),
            (typeof(ResetSavedGameValuesPatch), "GameNetworkManager.ResetSavedGameValues", new[] { RoundEvent.SavedValuesReset }),
            (typeof(EndOfGamePatch), "StartOfRound.EndOfGame", new[] { RoundEvent.EndOfGame }),
        };

        private static Harmony _harmony;

        /// <summary>
        /// Patches each vanilla method on its own, under one Harmony owner, so a method this game
        /// version lacks costs only its own events: that failure writes one warning naming the
        /// method and the events, and the others still install. Writes one receipt of how many
        /// events are live. Idempotent; called from <see cref="CorePlugin"/> Awake.
        /// </summary>
        internal static void Install()
        {
            if (_harmony != null)
                return;

            _harmony = new Harmony(CorePlugin.PluginGuid + ".roundevents");
            int patchedMethods = 0;
            int liveEvents = 0;
            foreach ((Type patch, string method, RoundEvent[] events) in Targets)
            {
                try
                {
                    _harmony.CreateClassProcessor(patch).Patch();
                    patchedMethods++;
                    liveEvents += events.Length;
                }
                catch (Exception ex)
                {
                    CorePlugin.Log?.LogWarning(
                        $"[Y4NGZCore.Lifecycle] Round event patch failed on {method} ({ex.GetType().Name}: {ex.Message}); "
                        + $"{string.Join(", ", events)} will not fire this session; check the game version.");
                    CorePlugin.Log?.LogDebug(ex);
                }
            }

            CorePlugin.Log?.LogInfo(
                $"[Y4NGZCore.Lifecycle] Round events: {liveEvents} of {Enum.GetValues(typeof(RoundEvent)).Length} live "
                + $"({patchedMethods} of {Targets.Length} vanilla methods patched).");
        }

        [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.Disconnect))]
        private static class DisconnectPatch
        {
            // __state is vanilla's own guard, so a repeat call while already disconnecting, or one
            // from the menu with no StartOfRound, raises neither Disconnecting nor Disconnected.
            [HarmonyPriority(Priority.First)]
            private static void Prefix(GameNetworkManager __instance, out bool __state)
            {
                __state = !__instance.isDisconnecting && StartOfRound.Instance != null;
                if (__state)
                    RoundEvents.Raise(RoundEvent.Disconnecting);
            }

            // Priority.Last, so a Disconnected subscriber (the monitor lease sweep) runs after the
            // default-priority Disconnect postfixes.
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(bool __state)
            {
                if (__state)
                    RoundEvents.Raise(RoundEvent.Disconnected);
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
        private static class ShipLeavePatch
        {
            private static void Postfix() => RoundEvents.Raise(RoundEvent.ShipLeft);
        }

        // A prefix on vanilla's own guard, so the event is raised before the body runs. The body
        // only sets shipLeftAutomatically and starts gameOverAnimation, which yields on
        // WaitUntil(shipHasLanded) before it calls ShipLeave, so ShipLeave does not run inside it.
        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ShipLeaveAutomatically))]
        private static class ShipLeaveAutomaticallyPatch
        {
            private static void Prefix(StartOfRound __instance)
            {
                if (!__instance.shipLeftAutomatically && !__instance.shipIsLeaving)
                    RoundEvents.Raise(RoundEvent.ShipLeftAutomatically);
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand")]
        private static class SetShipReadyToLandPatch
        {
            private static void Postfix() => RoundEvents.Raise(RoundEvent.ShipReadyToLand);
        }

        [HarmonyPatch(typeof(StartOfRound), "Start")]
        private static class StartPatch
        {
            private static void Postfix() => RoundEvents.Raise(RoundEvent.SessionStarted);
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ResetShip))]
        private static class ResetShipPatch
        {
            private static void Postfix() => RoundEvents.Raise(RoundEvent.RunReset);
        }

        [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.ResetSavedGameValues))]
        private static class ResetSavedGameValuesPatch
        {
            // Vanilla returns early unless hosting.
            private static void Postfix(GameNetworkManager __instance)
            {
                if (__instance.isHostingGame)
                    RoundEvents.Raise(RoundEvent.SavedValuesReset);
            }
        }

        // The iterator stub, which runs once when EndOfGameClientRpc's execute stage starts the
        // coroutine. Not EndOfGameClientRpc itself: the host enters that twice, once per RPC stage.
        [HarmonyPatch(typeof(StartOfRound), "EndOfGame", typeof(int), typeof(int), typeof(int))]
        private static class EndOfGamePatch
        {
            private static void Postfix() => RoundEvents.Raise(RoundEvent.EndOfGame);
        }
    }
}
