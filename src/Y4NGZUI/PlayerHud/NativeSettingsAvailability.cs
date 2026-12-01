using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (S4): what the HUD settings page asks to decide whether a built-in row exists in this game. The page
    /// installs the live probes while it runs (BepInEx's plugin list, the combat reticle provider and the visor
    /// stack); a probe left null answers "absent". Asked on every visibility check, never cached, so a provider
    /// registering after the page was built shows its row on the next refresh. Engine-free, so the settings rows
    /// install their own probes.
    /// </summary>
    internal static class NativeSettingsAvailability
    {
        internal const string BetterArmoryGuid = "com.y4ngz.betterarmory";

        /// <summary>Whether the BepInEx plugin with this GUID is loaded; null answers false.</summary>
        internal static Func<string, bool> PluginLoaded;

        /// <summary>Whether a weapon mod registered a combat reticle provider; null answers false.</summary>
        internal static Func<bool> WeaponProviderRegistered;

        /// <summary>
        /// Whether the visor post-process can never run this session, so Immersive's frame cannot draw (the
        /// <see cref="VisorPostFxHost.StagesCannotRun"/> state); null answers false. The page installs it.
        /// </summary>
        internal static Func<bool> VisorStackCannotRun;

        internal static bool IsPluginLoaded(string guid)
        {
            Func<string, bool> probe = PluginLoaded;
            return probe != null && probe(guid);
        }

        /// <summary>The Vanilla cursor icon row: a weapon mod with a crosshair is registered or BetterArmory is loaded.</summary>
        internal static bool WeaponProvider()
        {
            Func<bool> probe = WeaponProviderRegistered;
            return (probe != null && probe()) || IsPluginLoaded(BetterArmoryGuid);
        }

        /// <summary>
        /// The Helmet immersion, Glass depth and Fog strength rows: false while ImmersiveVisor is loaded, which turns
        /// those stages off.
        /// </summary>
        internal static bool VisorStagesAllowed() => VisorPostFxCoexistence.StagesAllowed(IsPluginLoadedProbe);

        // Cached once so the per-call probe does not allocate a delegate; it reads the current PluginLoaded when invoked.
        private static readonly Func<string, bool> IsPluginLoadedProbe = IsPluginLoaded;

        /// <summary>The <see cref="ImmersiveOffReason"/> for a visor stack that cannot run this session.</summary>
        internal const string VisorStackReason = "Visor effects";

        /// <summary>
        /// Why HUD Theme Immersive's frame cannot draw for the whole session, from the saved settings, the loaded mods
        /// and the visor stack: <see cref="HelmetSettings.ImmersionOffReason"/> first (Helmet immersion off, Show visor
        /// off, VR or ImmersiveVisor), then <see cref="VisorStackReason"/> (<see cref="VisorStackCannotRun"/>); null
        /// while all of them allow it. The moment (alive, in control, the visor shown, the pass drawing, an unmirrored
        /// picture) is not read, so a row that follows it does not flicker while the page is open.
        /// </summary>
        internal static string ImmersiveOffReason()
        {
            string reason = HelmetSettings.ImmersionOffReason(
                HelmetSettings.ImmersionEntry == null || HelmetSettings.ImmersionEntry.Value, !VisorSettings.HidesVisor,
                LcvrSession.InVr, IsPluginLoaded(VisorPostFxCoexistence.ImmersiveVisorGuid));
            if (reason != null)
                return reason;

            return VisorStackDown() ? VisorStackReason : null;
        }

        /// <summary>The visor stack cannot run this session (<see cref="VisorStackCannotRun"/>); false while no probe is installed.</summary>
        internal static bool VisorStackDown()
        {
            Func<bool> probe = VisorStackCannotRun;
            return probe != null && probe();
        }

        /// <summary>Drops every probe, so every rule answers "absent" until the page installs them again.</summary>
        internal static void Clear()
        {
            PluginLoaded = null;
            WeaponProviderRegistered = null;
            VisorStackCannotRun = null;
        }
    }
}
