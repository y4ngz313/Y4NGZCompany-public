using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-A): the visor post-process yields to ImmersiveVisor (the fork and original share
    /// <see cref="ImmersiveVisorGuid"/>) and to LethalCompanyVR while actually in VR. The host installs
    /// no stage; it writes <see cref="LogLine"/> once, which names ImmersiveVisor only: a VR session is logged
    /// once by <see cref="LcvrSession"/> for the HUD and the visor together.
    /// The cached VR probe and injected plugin probe also support headless regression rows.
    /// </summary>
    internal static class VisorPostFxCoexistence
    {
        /// <summary>ImmersiveVisor's BepInEx plugin GUID.</summary>
        internal const string ImmersiveVisorGuid = "ImmersiveVisor";

        /// <summary>The Info line naming ImmersiveVisor as the mod that keeps the visor stages off.</summary>
        internal const string DetectedLogLine =
            "[Y4NGZUI] ImmersiveVisor detected: Visor FX v2 stages off (rain, cracks, blood, fog, glass).";

        /// <summary>
        /// The line the host writes once when the stages are off: <see cref="DetectedLogLine"/> while ImmersiveVisor is
        /// loaded, else null (VR alone, or nothing, writes nothing here).
        /// </summary>
        internal static string LogLine(Func<string, bool> isLoaded) =>
            isLoaded != null && isLoaded(ImmersiveVisorGuid) ? DetectedLogLine : null;

        /// <summary>
        /// True outside VR when <paramref name="isLoaded"/> (a plugin-GUID probe, e.g.
        /// <c>Chainloader.PluginInfos.ContainsKey</c>) says ImmersiveVisor is not loaded.
        /// </summary>
        internal static bool StagesAllowed(Func<string, bool> isLoaded) =>
            !LcvrSession.InVr && (isLoaded == null || !isLoaded(ImmersiveVisorGuid));
    }
}
