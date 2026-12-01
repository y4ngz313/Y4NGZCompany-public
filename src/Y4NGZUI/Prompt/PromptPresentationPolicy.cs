using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H1): what the interaction cursor shows this frame. A theme that stands in for vanilla's
    /// cursor icon draws <see cref="Active"/>, dims <see cref="Disabled"/> and draws nothing for
    /// <see cref="Hidden"/>.
    /// </summary>
    internal enum PromptCursorState
    {
        Hidden = 0,
        Active = 1,
        Disabled = 2,
    }

    /// <summary>#1523 (S10): which of the two ControlTips consumer views a theme's renderer draws on a root.</summary>
    internal enum ControlTipsRootView
    {
        /// <summary>Neither consumer's root: the theme draws nothing and the view stays its own.</summary>
        None = 0,
        /// <summary>The combat reticle's root.</summary>
        Reticle = 1,
        /// <summary>The prompt overlay's host.</summary>
        Prompt = 2,
    }

    /// <summary>Shared by the live composer and its off-engine ownership/layout checks.</summary>
    internal static class PromptPresentationPolicy
    {
        internal const float ColumnWidth = 436f;
        internal const float RightMargin = 24f;
        internal const float BaseTop = 224f;

        internal static bool IncludesRawControlTips(HudSurfaceOwner owner) =>
            owner.Kind == HudSurfaceOwnerKind.Y4ngzUi;

        /// <summary>
        /// #1631 (SB1): the raw control-tip rows join the stack while Y4NGZUI owns ControlTips and
        /// <c>[Elements] Control Tips</c> does not hide them (<paramref name="tipsHidden"/>: Never with no critical
        /// prompt up). Ownership, the stock claims and the theme slot stay on <see cref="IncludesRawControlTips"/>;
        /// cursor tips, producer prompts and the hold ring are not raw rows.
        /// </summary>
        internal static bool ComposesRawControlTips(HudSurfaceOwner owner, bool tipsHidden) =>
            !tipsHidden && IncludesRawControlTips(owner);

        /// <summary>
        /// #1614 (S2): while ControlTips is Stock, Y4NGZUI draws no prompt row of its own and does not restyle or
        /// disable the stock or source texts; its producer lines go into vanilla's own control-tip column.
        /// </summary>
        internal static bool UsesStockColumn(HudSurfaceOwner owner) => owner.Kind == HudSurfaceOwnerKind.Stock;

        internal static bool BlocksPresetTint(bool promptSubtree, bool controlTipTarget, HudSurfaceOwner owner) =>
            promptSubtree || (controlTipTarget && owner.Kind != HudSurfaceOwnerKind.Stock);

        internal static bool ShouldTintStockHold(HudSurfaceOwner owner, object holdGraphic) =>
            holdGraphic != null && owner.Kind == HudSurfaceOwnerKind.Stock
            && StockHudHandback.MayTint(holdGraphic);

        internal static float StackTop(float baseTop, float reservedTop) => Math.Max(baseTop, reservedTop);

        /// <summary>
        /// #1523 (H1): a ControlTips theme slot (the prompt overlay's and the combat reticle's) binds
        /// only while Y4NGZUI owns ControlTips, its view exists and the active package renders
        /// ControlTips, so Vanilla, Off and a third-party owner never bind either view.
        /// </summary>
        internal static bool BindsThemeSlot(HudSurfaceOwner owner, bool viewExists, bool themeRenders) =>
            viewExists && themeRenders && IncludesRawControlTips(owner);

        /// <summary>
        /// #1523 (S10): the view a ControlTips theme draws on a root: the reticle's chrome on the combat
        /// reticle's root, before anything else, so its root never gets the prompt's prefab (whose stock claim
        /// would hide the reticle); the prompt's view on the overlay's host; nothing on any other root.
        /// </summary>
        internal static ControlTipsRootView RootView(bool reticleRoot, bool promptHost) =>
            reticleRoot ? ControlTipsRootView.Reticle
            : promptHost ? ControlTipsRootView.Prompt
            : ControlTipsRootView.None;

        /// <summary>
        /// #1523 (H1): the interaction cursor a theme draws in place of vanilla's icon. Hidden while the
        /// icon is off or while the combat reticle stands in for it. Disabled only while vanilla shows the
        /// hovered, non-interactable trigger's disabled-hover sprite, so a stale hovered trigger never
        /// dims a pickup icon.
        /// </summary>
        internal static PromptCursorState CursorState(bool iconShown, bool reticleSuppressesIcon,
            bool hoveringTrigger, bool triggerInteractable, bool showsDisabledHoverIcon)
        {
            if (!iconShown || reticleSuppressesIcon)
                return PromptCursorState.Hidden;
            return hoveringTrigger && !triggerInteractable && showsDisabledHoverIcon
                ? PromptCursorState.Disabled
                : PromptCursorState.Active;
        }

        internal static bool AppendDistinct(string[] rows, ref int count, string text,
            bool rawControlTip, HudSurfaceOwner owner)
        {
            if ((rawControlTip && !IncludesRawControlTips(owner))
                || count >= rows.Length || string.IsNullOrWhiteSpace(text))
                return false;

            for (int i = 0; i < count; i++)
            {
                if (string.Equals(rows[i], text, StringComparison.Ordinal))
                    return false;
            }

            rows[count++] = text;
            return true;
        }
    }
}
