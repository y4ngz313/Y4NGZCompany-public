using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// Owns the persisted <c>[Theme] Insanity HUD Dropout</c> key, bound right after Immersive Light. Default true: as
    /// insanity sets in, the local player's HUD flickers and then goes dark for a few seconds, in every theme and at
    /// any Immersive Light. Read per use, so a save or a config reload applies at once. Client-local: nothing here
    /// replicates.
    /// </summary>
    internal static class HudDropoutSettings
    {
        internal const string Key = "Insanity HUD Dropout";

        internal static ConfigEntry<bool> Enabled { get; private set; }

        /// <summary>The dropout is on; false while unbound.</summary>
        internal static bool On => Enabled != null && Enabled.Value;

        internal static void BindConfig(ConfigFile config)
        {
            if (Enabled != null || config == null)
                return;

            Enabled = config.Bind(UiTheme.ConfigSection, Key, true,
                "In every HUD theme: as insanity sets in, the HUD flickers, then goes dark for a few seconds; longer when "
                + "insanity comes back or peaks. Off: the HUD never goes dark from insanity.");
        }
    }
}
