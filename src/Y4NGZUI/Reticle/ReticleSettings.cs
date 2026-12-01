using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// Local reticle switches. The interaction cue additionally requires a registered weapon
    /// provider (BetterArmory) that reports a held weapon; the cursor-icon mode is superseded by
    /// the provider's own value when one is registered. The centre crosshair needs no provider.
    /// </summary>
    internal static class ReticleSettings
    {
        internal const string ConfigSection = "Elements";

        private static ConfigEntry<bool> _interactionReticleEnabled;
        private static ConfigEntry<bool> _showCrosshair;
        private static ConfigEntry<VanillaCursorIconMode> _cursorIconMode;

        internal static bool InteractionReticleEnabled =>
            _interactionReticleEnabled?.Value != false;

        /// <summary>Whether the always-on centre crosshair is requested; off until the key is bound and set.</summary>
        internal static bool ShowCrosshair => _showCrosshair?.Value == true;

        internal static VanillaCursorIconMode CursorIconMode =>
            _cursorIconMode?.Value ?? VanillaCursorIconMode.Hide;

        /// <summary>The <c>[Elements] Show Crosshair</c> key, for the settings row; null while unbound.</summary>
        internal static ConfigEntry<bool> ShowCrosshairEntry => _showCrosshair;

        /// <summary>The <c>[Elements] Vanilla Cursor Icon</c> key, for the settings row; null while unbound.</summary>
        internal static ConfigEntry<VanillaCursorIconMode> CursorIconEntry => _cursorIconMode;

        internal static void BindConfig(ConfigFile config)
        {
            _interactionReticleEnabled = config.Bind(
                ConfigSection,
                "Interaction Reticle",
                true,
                "Show Y4NGZUI's center cue while holding a weapon that draws a crosshair and targeting a pickup or interactable. Requires a weapon provider such as Better Armory; without one the vanilla interaction icon is left untouched.");
            _showCrosshair = config.Bind(
                ConfigSection,
                "Show Crosshair",
                false,
                "Show a small crosshair at the centre of the screen whenever the HUD shows, in every theme. A held weapon's crosshair replaces it, and the interaction icon replaces it while you look at something you can use. It does not fade when the HUD is idle.");
            _cursorIconMode = config.Bind(
                ConfigSection,
                "Vanilla Cursor Icon",
                VanillaCursorIconMode.Hide,
                "How the game's center interaction icon coexists with Y4NGZUI's reticle: Hide turns it off, Fade fades it out, Show keeps it.");
        }
    }
}
