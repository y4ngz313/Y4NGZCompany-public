namespace Y4NGZCompany.ShipSystems.Rendering
{
    /// <summary>
    /// The immutable HDRP frame-settings profile a camera's owner gives it through
    /// <see cref="CameraRenderProfile"/>. A role is set once by the camera's owner and is the
    /// resting state every effect lease is layered over.
    /// </summary>
    internal enum CameraRenderRole
    {
        /// <summary>No profile: the camera keeps the frame settings it was created with.</summary>
        None = 0,

        /// <summary>
        /// A private offscreen UI camera: post-processing, custom post-processing, after-post,
        /// exposure and volumetrics off. The fuel, battery, monitor-row and quota rigs.
        /// </summary>
        Unlit = 1,

        /// <summary>
        /// A compositor that renders only a canvas of already-rendered textures: <see cref="Unlit"/>
        /// plus every lighting, shadow, screen-space, probe, decal and custom pass.
        /// </summary>
        UiCompositor = 2,

        /// <summary>
        /// A security-feed camera. The strip set is fixed for the whole bind and settings leases on it
        /// are refused; effects on a feed are overlays composited after the feed renders.
        /// </summary>
        Feed = 3
    }
}
