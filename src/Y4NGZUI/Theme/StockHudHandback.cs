using System;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (D2): the one ordering rule for handing a restyled vanilla HUD object back to the
    /// stock HUD. <c>Vanilla</c> turns off everything Y4NGZUI owns, yet the <c>Color Theme</c>
    /// preset still tints the stock HUD, so a surface that loses ownership restores the stock
    /// color it captured at attach and only then has the current preset laid over it.
    ///
    /// <para><b>Why the pair runs inside one call.</b> Ownership loss reaches the surfaces through
    /// several listeners (the <c>HUD Theme</c> switch, a coverage key edit, <c>HUDManager.Start</c>,
    /// the ship landing all re-resolve and raise <c>OwnershipChanged</c>), and multicast order is
    /// not a contract. Each surface therefore calls <see cref="HandBack"/> from its own restore
    /// path: whatever tint another listener landed before that restore is overwritten by the stock
    /// color, and the tint that follows is laid over stock. The surfaces restyle disjoint
    /// objects and the tint is idempotent, so the end state is the same in every order.</para>
    ///
    /// <para><b>Scoped to the objects handed back.</b> The tint step applies the recolor's own
    /// HUD rules, but while it runs <see cref="MayTint"/> admits only the objects this hand-back
    /// names. A surface Y4NGZUI still owns (chat while Chat coverage is on) keeps exactly
    /// the color its owner set. The hotbar renderer owns the utility slot through
    /// <c>UtilitySlot</c>; Vitals never touches it.</para>
    ///
    /// <para>Engine-free on purpose: <c>GlobalUiToggleRegression</c> links this file and drives it
    /// through Core's real ownership resolver.</para>
    /// </summary>
    internal static class StockHudHandback
    {
        /// <summary>
        /// Lays the current color preset over the handed-back stock objects it is given, and does
        /// nothing at the Default preset. <c>VanillaUiThemePolish</c> installs it for its lifetime;
        /// while it is null a hand-back only restores.
        /// </summary>
        internal static Action<object[]> PresetTint;

        // The objects of the hand-back in progress; null outside one.
        private static object[] _handedBack;

        /// <summary>
        /// The stock color of an object a surface is about to restyle. The recolor's pre-tint
        /// snapshot outranks the live color: with a non-Default preset at attach, or on a
        /// rebuild after a Vanilla period, the live color is already the preset tint.
        /// </summary>
        internal static Color Baseline(bool hasPreTintSnapshot, Color preTintSnapshot, Color live)
        {
            return hasPreTintSnapshot ? preTintSnapshot : live;
        }

        /// <summary>
        /// Restores the stock baseline first, then lays the current preset over
        /// <paramref name="handedBack"/> and nothing else. The array is the surface's own, built
        /// once at attach, so a hand-back allocates nothing.
        /// </summary>
        internal static void HandBack(object[] handedBack, Action restoreStockBaseline)
        {
            restoreStockBaseline();
            Action<object[]> tint = PresetTint;
            if (tint == null || handedBack == null)
                return;

            object[] outer = _handedBack;
            _handedBack = handedBack;
            try
            {
                tint(handedBack);
            }
            finally
            {
                _handedBack = outer;
            }
        }

        /// <summary>
        /// Whether the recolor may paint <paramref name="target"/> now: always outside a hand-back,
        /// and inside one only when the hand-back names it.
        /// </summary>
        internal static bool MayTint(object target)
        {
            object[] scope = _handedBack;
            if (scope == null)
                return true;

            for (int i = 0; i < scope.Length; i++)
            {
                if (ReferenceEquals(scope[i], target))
                    return true;
            }

            return false;
        }
    }
}
