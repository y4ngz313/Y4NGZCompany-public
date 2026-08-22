namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    // Compatibility facade retained for the existing round and soldier call sites.
    // The registry owns all allowlisting, pursuit, and authentic hit-window logic.
    internal static class BlacksiteMonsterTargeting
    {
        internal static void Reset()
        {
            BlacksiteMonsterCombatAdapterRegistry.Reset();
        }

        internal static void ForceAggro(EnemyAI enemy, BlacksiteSoldierAI soldier, float seconds)
        {
            BlacksiteMonsterCombatAdapterRegistry.ForceAggro(enemy, soldier, seconds);
        }

        internal static void SignalSoldierThreat(BlacksiteSoldierAI soldier, float radius, float seconds)
        {
            BlacksiteMonsterCombatAdapterRegistry.SignalSoldierThreat(soldier, radius, seconds);
        }

        internal static void UpdateRuntime()
        {
            BlacksiteMonsterCombatAdapterRegistry.UpdateRuntime();
        }

        internal static bool TryHandleEnemyCollision(EnemyAI enemy, BlacksiteSoldierAI soldier)
        {
            return BlacksiteMonsterCombatAdapterRegistry.TryHandleEnemyCollision(enemy, soldier);
        }
    }
}
