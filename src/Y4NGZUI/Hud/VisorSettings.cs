using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): owns the persisted <c>[Visor FX] Show Visor</c> and <c>Visor Cracks</c> keys. Both default to
    /// true. Show Visor on leaves vanilla's visor as it is. Visor Cracks on shows the visor post-process cracks
    /// (#1789 W5-C), and <see cref="VisorDriver"/> hides vanilla's cracks only while ours draw; off hides both. Read per
    /// use, so a save applies at once. Every theme.
    /// </summary>
    internal static class VisorSettings
    {
        internal const string ConfigSection = "Visor FX";
        internal const string ShowVisorRowId = "y4ngz.ui.show-visor";

        internal static ConfigEntry<bool> ShowVisor { get; private set; }
        internal static ConfigEntry<bool> ShowVisorCracks { get; private set; }

        /// <summary>Show Visor is off; false while unbound.</summary>
        internal static bool HidesVisor => ShowVisor != null && !ShowVisor.Value;

        /// <summary>Visor Cracks is off; false while unbound.</summary>
        internal static bool HidesCracks => ShowVisorCracks != null && !ShowVisorCracks.Value;

        internal static void BindConfig(ConfigFile config)
        {
            if (ShowVisor != null || config == null)
                return;

            ShowVisor = config.Bind(ConfigSection, "Show Visor", true,
                "Show the helmet visor around your view. Off hides its renderers and the visor cracks, whatever Visor Cracks says.");
            ShowVisorCracks = config.Bind(ConfigSection, "Visor Cracks", true,
                "Show the cracks on the visor while hurt, when Show Visor is on. Off hides them without changing when the game shows them.");
        }
    }
}
