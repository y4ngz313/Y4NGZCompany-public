using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (S4, W5-F), #1882 (R6-F): a valve's per-frame Update reports how far the local player is from it, and where
    /// it is, while it blows steam; the nearest one drives the visor fog (<see cref="VisorFogStage"/>): its distance the
    /// fog's strength, its position the side the steam arrives from. A postfix on the valve's own Update rather than a
    /// scan: it covers valves spawned mid-round, mirrors the live branch vanilla uses for its condensation
    /// (SteamValveHazard.cs:79-87) and needs no FindObjects. Each valve reports the distance vanilla measures, and the
    /// frame's minimum is kept together with that valve's position. Client-local: every client measures its own player.
    /// </summary>
    [HarmonyPatch(typeof(SteamValveHazard), nameof(SteamValveHazard.Update))]
    internal static class VisorFogSteamValvePatch
    {
        private static float _nearest = float.PositiveInfinity;
        private static Vector3 _nearestPosition;
        private static int _frame = int.MinValue;

        /// <summary>
        /// The nearest burst valve's distance in metres this frame or the previous one (one frame of slack: the valves'
        /// Update and the fog tick run in an unspecified order), or <see cref="float.PositiveInfinity"/> when no valve
        /// reported.
        /// </summary>
        internal static float NearestSteamDistance() =>
            _frame >= Time.frameCount - 1 ? _nearest : float.PositiveInfinity;

        /// <summary>
        /// The world position (its <c>valveAudio</c>, where vanilla measures from) of the valve
        /// <see cref="NearestSteamDistance"/> reports, with the same one frame of slack; false and zero when no valve
        /// reported.
        /// </summary>
        internal static bool TryGetNearestSteamPosition(out Vector3 position)
        {
            if (_frame >= Time.frameCount - 1)
            {
                position = _nearestPosition;
                return true;
            }

            position = Vector3.zero;
            return false;
        }

        /// <summary>Forget the reading (row off, reset, teardown).</summary>
        internal static void ClearSteam()
        {
            _nearest = float.PositiveInfinity;
            _nearestPosition = Vector3.zero;
            _frame = int.MinValue;
        }

        [HarmonyPostfix]
        private static void Postfix(SteamValveHazard __instance) => RecordSteamValve(__instance);

        private static void RecordSteamValve(SteamValveHazard valve)
        {
            if (!VisorFogSettings.Enabled || valve == null)
                return;

            if (!valve.valveHasBurst || valve.valveHasBeenRepaired || valve.fogAnimator == null || valve.valveAudio == null)
                return;

            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            if (local == null)
                return;

            Vector3 position = valve.valveAudio.transform.position;
            float distance = Vector3.Distance(local.transform.position, position);
            int frame = Time.frameCount;
            if (frame != _frame)
            {
                _frame = frame;
                _nearest = distance;
                _nearestPosition = position;
            }
            else if (distance < _nearest)
            {
                _nearest = distance;
                _nearestPosition = position;
            }
        }
    }
}
