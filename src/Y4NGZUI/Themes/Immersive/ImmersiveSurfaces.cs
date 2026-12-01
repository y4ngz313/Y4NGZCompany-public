namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The plugin's one <see cref="ImmersiveSurfaceRegistry"/>: this assembly's frame renderers, handed out while the frame draws.</summary>
    internal static class ImmersiveSurfaces
    {
        internal static readonly ImmersiveSurfaceRegistry Live =
            ImmersiveSurfaceRegistry.Scan(() => ImmersiveFrame.Draws, typeof(ImmersiveSurfaces).Assembly);
    }
}
