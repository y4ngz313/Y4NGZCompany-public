using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// Local reticle switches. The interaction cue additionally requires a registered weapon
    /// provider (BetterArmory) that reports a held weapon; the cursor-icon mode is superseded by
    /// the provider's own value when one is registered.
    /// </summary>
    internal static class ReticleSettings
    {
        private static ConfigEntry<bool> _interactionReticleEnabled;
        private static ConfigEntry<VanillaCursorIconMode> _cursorIconMode;

        internal static bool InteractionReticleEnabled =>
            _interactionReticleEnabled?.Value != false;

        internal static VanillaCursorIconMode CursorIconMode =>
            _cursorIconMode?.Value ?? VanillaCursorIconMode.Hide;

        internal static void BindConfig(ConfigFile config)
        {
            _interactionReticleEnabled = config.Bind(
                "World Feedback",
                "Interaction Reticle Enabled",
                true,
                "Show Y4NGZUI's center cue while holding a weapon that draws a crosshair and targeting a pickup or interactable. Requires a weapon provider such as Better Armory; without one the vanilla interaction icon is left untouched.");
            _cursorIconMode = config.Bind(
                "Crosshair",
                "Vanilla Cursor Icon",
                VanillaCursorIconMode.Hide,
                "How the vanilla center interaction icon coexists with Y4NGZUI's reticle.");
        }
    }
}
