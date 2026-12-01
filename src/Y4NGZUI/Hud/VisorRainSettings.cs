using BepInEx.Configuration;

namespace Y4NGZUI
{
    internal static class VisorRainSettings
    {
        internal const string ConfigSection = "Visor FX";

        internal static ConfigEntry<bool> VisorRain { get; private set; }

        internal static bool Enabled => VisorRain != null && VisorRain.Value;

        internal static void BindConfig(ConfigFile config)
        {
            if (VisorRain != null || config == null)
                return;

            VisorRain = config.Bind(ConfigSection, "Visor Rain", true,
                "Rain lands and runs on the visor outdoors in rain or storms: it draws its own moving droplets on the glass instead of asking for the stock helmet condensation. Hidden with Show Visor.");
        }
    }
}
