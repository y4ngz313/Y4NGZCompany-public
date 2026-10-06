using HarmonyLib;

namespace Y4NGZCompany.Experience.Audio
{
    [HarmonyPatch]
    internal static class CompanyAudioPatch
    {
        [HarmonyPatch(typeof(StartOfRound), "StartGame")]
        [HarmonyPostfix]
        private static void PostStartGame()
        {
            CompanyAudioManager.StartRound();
        }

        [HarmonyPatch(typeof(StartOfRound), "EndOfGame")]
        [HarmonyPostfix]
        private static void PostEndOfGame()
        {
            CompanyAudioManager.EndRound();
        }

        /// <summary>
        /// G1. A disconnect never raises <c>EndOfGame</c>, so before this the round stayed "active"
        /// after leaving a lobby: <c>_roundActive</c> held, the tick coroutine kept running, and the
        /// ground/atmosphere beds, music and spot emitters kept playing over the main menu, with the
        /// aggro set and the anchors still holding references to destroyed enemies and interior
        /// objects. <c>EndRound</c> is the same teardown <c>EndOfGame</c> performs and is safe to
        /// run when no round is active, so the session boundary every other plugin in this repo
        /// uses gets the same treatment.
        /// </summary>
        [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.Disconnect))]
        [HarmonyPostfix]
        private static void PostDisconnect()
        {
            CompanyAudioManager.EndRound();
        }

        [HarmonyPatch(typeof(RoundManager), "AdvanceHourAndSpawnNewBatchOfEnemies")]
        [HarmonyPostfix]
        private static void PostAdvanceHourAndSpawnNewBatchOfEnemies()
        {
            CompanyAudioManager.OnSpawnWave();
        }

        [HarmonyPatch(typeof(EnemyAI), "SetMovingTowardsTargetPlayer")]
        [HarmonyPostfix]
        private static void PostSetMovingTowardsTargetPlayer(EnemyAI __instance)
        {
            CompanyAudioManager.OnEnemyAggro(__instance);
        }
    }
}
