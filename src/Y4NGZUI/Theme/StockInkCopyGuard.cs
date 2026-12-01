namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (C2): the decisions behind <c>StockRoleMeshEffect</c> and <c>HotbarThemeMeshEffect</c> staying off
    /// Instantiate copies. Both effects are components this plugin adds to a stock graphic (a scan node, the
    /// battery icon, a slot frame) and other mods <c>Instantiate</c> those stock objects (a scan node is cloned
    /// as a survey mark, a slot frame as an extra slot). Unity copies serialized data only, so a copy of the
    /// effect has every private, non-serialized field at its default: it would recolor the clone with a default
    /// role (a cloned enemy scan node painted as the battery icon's Secondary) and no bookkeeping would ever
    /// strip it. The effects therefore mark themselves: a static flag set only around this plugin's own
    /// <c>AddComponent</c> and a private flag its attach sets afterwards (the <c>ScanStockConcealer</c>
    /// pattern). Engine-free, so GlobalUiToggleRegression drives the decisions for real.
    /// </summary>
    internal static class StockInkCopyGuard
    {
        /// <summary>What an attach does with an effect already on the graphic.</summary>
        internal enum ExistingStep
        {
            /// <summary>Ours and live: the attach reuses it.</summary>
            Keep,

            /// <summary>Ours but already released this frame: destroyed at once, then a fresh one attached.</summary>
            DestroyNow,

            /// <summary>An Instantiate copy: never adopted; disabled and destroyed (deferred), ours attached.</summary>
            DestroyDeferred,
        }

        /// <summary>
        /// True for an effect nobody here attached: not inside this plugin's own AddComponent and never marked
        /// by its attach. An original runs Awake either inside the attach (<paramref name="attaching"/>) or on
        /// its first activation (already marked); anything else is an Instantiate copy.
        /// </summary>
        internal static bool IsCopy(bool attaching, bool original) => !attaching && !original;

        /// <summary>
        /// Whether a feedback driver (<c>HudPulseDriver</c>, <c>ScanNodeFadeDriver</c>) may act: false for a copy,
        /// also on an inactive clone whose Awake has not run yet. A copy changed nothing, so it restores nothing
        /// and only removes itself in Awake.
        /// </summary>
        internal static bool Acts(bool attaching, bool original) => !IsCopy(attaching, original);

        /// <summary>
        /// Whether the effect may rewrite vertices. A copy, also one on an inactive clone whose Awake has not
        /// run yet, passes the stock vertices through untouched.
        /// </summary>
        internal static bool Recolors(bool original) => original;

        /// <summary>What an attach does with the effect it finds on the graphic.</summary>
        internal static ExistingStep StepFor(bool original, bool enabled)
        {
            if (!original)
                return ExistingStep.DestroyDeferred;
            return enabled ? ExistingStep.Keep : ExistingStep.DestroyNow;
        }
    }
}
