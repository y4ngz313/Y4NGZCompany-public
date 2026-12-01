using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S3): when a consumer must hand back a stock view a hide-only claim let go of. While the claim
    /// hides the view for its carrier prefab the Color Theme recolor skips it, so a preset change meanwhile
    /// is missed; the claim ending while the consumer stays engaged (the carrier yielded or was disengaged,
    /// or the theme left the package) leaves the view stock with stale colors. Read once per evaluation,
    /// after the consumer's Refresh. Engine-free and allocation-free.
    /// </summary>
    internal sealed class HideOnlyReleaseEdge
    {
        private bool _held;

        /// <summary>
        /// Records whether a hide-only claim hides <paramref name="slot"/>'s view now. True exactly once when
        /// one hid it at the previous call and the view is stock now; a drawing attachment that took the view
        /// over owns its colors, so that is not a release.
        /// </summary>
        internal bool Released(HudSurfaceSlot slot)
        {
            HudSurfaceAttachment attachment = slot.Attachment;
            bool held = HudHideOnlyRenderer.Hides(attachment);
            bool released = _held && !held && (attachment == null || HudHideOnlyRenderer.Yields(attachment));
            _held = held;
            return released;
        }

        /// <summary>Forgets the claim: the consumer handed the view back itself (coverage off, teardown).</summary>
        internal void Reset() => _held = false;
    }
}
