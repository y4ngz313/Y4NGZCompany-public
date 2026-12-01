namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The one switch between the Menu Scale and the bend: whether the menu bends at the panel's current uniform scale. True at
    /// every scale: at Menu Scale 1.5 the bent top corners may leave the screen, which Lawson accepted. "Flat above 1.25" would
    /// be <c>menuScale &lt;= 1.25f</c>. <see cref="VisorMenuBendLife"/> reads it at attach and when the scale changes; a change
    /// across it is a lifecycle restore (state Off), never a fault. Engine-free.
    /// </summary>
    internal static class VisorMenuBendGate
    {
        internal static bool Allows(float menuScale) => true;
    }
}
