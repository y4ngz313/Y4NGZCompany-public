namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>When the Immersive frame draws its surfaces; otherwise Vanilla draws them.</summary>
    internal static class ImmersiveFrameGate
    {
        /// <summary>
        /// True exactly when every condition holds: Immersive's package is the active theme package
        /// (<paramref name="themeActive"/>, which also means not in VR and Hairline's prefabs complete); Helmet Immersion is
        /// on (<paramref name="helmetImmersion"/>, which VR and ImmersiveVisor turn off); the visor stages are available,
        /// which Show Visor off takes away (<paramref name="stagesAvailable"/>); the visor pass is enabled, which the cart's
        /// third-person camera and the mainframe seat take away by hiding the visor (<paramref name="passEnabled"/>); there
        /// is a local player (<paramref name="hasLocalPlayer"/>) who is alive (<paramref name="alive"/>) and controlled,
        /// not spectated (<paramref name="controlled"/>); and the camera picture is not mirrored
        /// (<paramref name="pictureUnmirrored"/>, vanilla's flip camera setting off), as the rim lines are measured
        /// unmirrored.
        /// </summary>
        internal static bool Draws(bool themeActive, bool helmetImmersion, bool stagesAvailable, bool passEnabled,
            bool hasLocalPlayer, bool alive, bool controlled, bool pictureUnmirrored) =>
            themeActive && helmetImmersion && stagesAvailable && passEnabled && hasLocalPlayer && alive && controlled
            && pictureUnmirrored;
    }
}
