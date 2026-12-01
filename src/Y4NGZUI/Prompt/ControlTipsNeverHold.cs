using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): <c>[Elements] Control Tips = Never</c> on the stock HUD. While the stock HUD draws the control tips
    /// (ControlTips owned by Stock: the Vanilla theme, or a theme with the surface Off) and
    /// <see cref="ControlTipsVisibility.HidesTips"/>, one instant hold on the Tooltips group, element passed. It lets go
    /// in the same call when a critical prompt begins, the mode or the theme changes, the HUD is replaced or the
    /// session resets; any other holder keeps its own claim. A theme that owns ControlTips filters the raw rows in the
    /// prompt stack instead. The hold ring is not a HUDElement and is never touched. Engine-free apart from
    /// <see cref="CanvasGroup"/> identity; allocation-free per frame.
    /// </summary>
    internal static class ControlTipsNeverHold
    {
        internal const string Holder = "Y4NGZUI.ControlTipsNever";

        private static HUDElement _element;
        private static bool _held;
        private static bool _subscribed;

        /// <summary>Subscribes every edge that can end the hold. Idempotent.</summary>
        internal static void Initialize()
        {
            if (_subscribed)
                return;

            _subscribed = true;
            ControlTipsVisibility.SettingsChanged += Resync;
            HudCriticalPrompt.Changed += Resync;
            HudSurfaceOwnership.OwnershipChanged += Resync;
        }

        /// <summary>Plugin teardown: the subscriptions and the hold go.</summary>
        internal static void Shutdown()
        {
            if (_subscribed)
            {
                _subscribed = false;
                ControlTipsVisibility.SettingsChanged -= Resync;
                HudCriticalPrompt.Changed -= Resync;
                HudSurfaceOwnership.OwnershipChanged -= Resync;
            }
            ResetForSession();
        }

        /// <summary>
        /// Every local frame with the HUD's Tooltips element: holds (and re-asserts against vanilla's targetAlpha
        /// lerp) or releases. A different element than last time drops the old hold first. With the mode on Vanilla
        /// and nothing held it writes nothing.
        /// </summary>
        internal static void Sync(HUDElement tooltips)
        {
            if (!ReferenceEquals(_element, tooltips))
            {
                ResetForSession();
                _element = tooltips;
            }

            CanvasGroup group = tooltips != null ? tooltips.canvasGroup : null;
            if (group != null && Holds(HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips)))
            {
                HudSuppressionRegistry.Suppress(group, Holder, tooltips);
                _held = true;
            }
            else
            {
                Release();
            }
        }

        /// <summary>Session reset or a replaced HUD: only this holder's claim goes, at once.</summary>
        internal static void ResetForSession()
        {
            Release();
            _element = null;
        }

        /// <summary>The stock HUD draws the tips and Never hides them this frame.</summary>
        internal static bool Holds(HudSurfaceOwner owner) =>
            owner.Kind == HudSurfaceOwnerKind.Stock && ControlTipsVisibility.HidesTips;

        // The edges re-evaluate the element last synced, in the same call that raised them.
        private static void Resync() => Sync(_element);

        // Holder-wide, so a group destroyed with its HUD is dropped as well.
        private static void Release()
        {
            if (!_held)
                return;

            _held = false;
            HudSuppressionRegistry.ReleaseAll(Holder);
        }
    }
}
