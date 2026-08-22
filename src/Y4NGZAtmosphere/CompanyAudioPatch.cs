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
