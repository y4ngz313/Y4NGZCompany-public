using HarmonyLib;

namespace Y4NGZUI
{
    /// <summary>Lifecycle wiring only; each surface owns and releases its own stock claims.</summary>
    internal static class DeskSaleSurfaces
    {
        internal static void Install(Harmony harmony)
        {
            DeskSaleHud.Install(harmony);
            ScrapCollectedHud.Install(harmony);
        }

        internal static void Teardown()
        {
            try { DeskSaleHud.Teardown(); }
            finally { ScrapCollectedHud.Teardown(); }
        }

        internal static void ResetRound()
        {
            try { DeskSaleHud.ResetRound(); }
            finally { ScrapCollectedHud.ResetRound(); }
        }
    }
}
