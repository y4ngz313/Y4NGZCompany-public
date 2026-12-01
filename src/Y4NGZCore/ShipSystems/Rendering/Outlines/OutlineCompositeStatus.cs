namespace Y4NGZCompany.ShipSystems.Rendering.Outlines
{
    /// <summary>
    /// #1760 D6: what the last <see cref="OutlineEffect.Composite"/> call did, so an owner can log why a
    /// feed shows no outline. <see cref="Drawn"/> means the mask and halo commands ran, not that a
    /// pixel changed: a target wholly hidden behind a wall gets no halo when hidden parts are not drawn.
    /// </summary>
    internal enum OutlineCompositeStatus
    {
        /// <summary>No composite was attempted on this effect yet.</summary>
        None,

        /// <summary>The mask was drawn and the halo composited over the display.</summary>
        Drawn,

        /// <summary>The effect is not active and enabled.</summary>
        Inactive,

        /// <summary>The overlay lease is missing, ended or revoked by the feed guard.</summary>
        NoLease,

        /// <summary>No enabled target renderer (or shared marker) to draw.</summary>
        NoTargets,

        /// <summary>
        /// <see cref="OutlineEffect.DepthTestAgainstDisplay"/> is on but the display has no depth buffer the
        /// mask can read (none, multisampled, not 2D, or not created). Fails closed: nothing is drawn, never
        /// through walls.
        /// </summary>
        NoDepth,

        /// <summary>No display, source camera, shaders, materials or halo textures.</summary>
        NoResources
    }
}
