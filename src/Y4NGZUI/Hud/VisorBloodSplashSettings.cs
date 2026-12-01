using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// The <c>[Visor FX] Visor Blood Splash</c> config-file key, with no page row; on by default. It adds BloodVFX gore near you to the
    /// visor blood, so it does nothing while <see cref="VisorBloodSettings"/> is off or BloodVFX is absent.
    /// </summary>
    internal static class VisorBloodSplashSettings
    {
        internal const string ConfigSection = "Visor FX";

        internal static ConfigEntry<bool> VisorBloodSplash { get; private set; }

        internal static bool Enabled => VisorBloodSplash != null && VisorBloodSplash.Value;

        internal static void BindConfig(ConfigFile config)
        {
            if (VisorBloodSplash != null || config == null)
                return;

            VisorBloodSplash = config.Bind(ConfigSection, "Visor Blood Splash", true,
                "Blood from gore near you splashes the visor: a creature or player hit or killed near you when it sprays your way, and any body gibbed within 5 m whichever way you face. Needs BloodVFX installed and works only while Visor Blood is on.");
        }
    }
}
