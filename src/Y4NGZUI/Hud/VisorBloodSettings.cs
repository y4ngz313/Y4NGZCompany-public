using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>The <c>[Visor FX] Visor Blood</c> config-file key, with no page row; on by default.</summary>
    internal static class VisorBloodSettings
    {
        internal const string ConfigSection = "Visor FX";

        internal static ConfigEntry<bool> VisorBlood { get; private set; }

        internal static bool Enabled => VisorBlood != null && VisorBlood.Value;

        internal static void BindConfig(ConfigFile config)
        {
            if (VisorBlood != null || config == null)
                return;

            VisorBlood = config.Bind(ConfigSection, "Visor Blood", true,
                "Blood splashes on the visor when you are cut, bitten, struck or shot, and fades over a few seconds. Hidden with Show Visor.");
        }
    }
}
