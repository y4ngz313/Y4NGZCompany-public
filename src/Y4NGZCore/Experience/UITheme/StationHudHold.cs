using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// #1523 (S2): the station HUD hide on vanilla's stock HUD, keyed by holder. Hides every stock element group but
    /// Tooltips, which carries the station's own control tips, through <see cref="HudSuppressionRegistry"/>: alpha 0
    /// (no floor), fading over <see cref="FadeSeconds"/>, each group handed back to its prior state when its last holder
    /// releases, so stacking with any other holder of the same groups is the registry's job.
    ///
    /// <para><b>Why this exists.</b> The registry is internal to the Y4NGZ family. This is its public, stateless face
    /// for the owners that cannot see it: Y4NGZUpgrades' purchase menu, which reaches Core by name-only reflection
    /// (every public overload takes one <c>string</c>, so <c>GetMethod("Hold", new[] { typeof(string) })</c> binds
    /// it), and the Ship Systems turret console's fallback for profiles without Y4NGZUI. Owners that already hold the
    /// HUD through their own hold classes keep them. Whether to hold at all is the owner's call, normally
    /// <c>Y4NGZCore.Modules.Hud.StationHudHideSignal.HideAtStations</c>.</para>
    ///
    /// <para>The element is passed to the registry with its group (vanilla lerps each group toward the element's
    /// targetAlpha every frame, so the element's target is held with it). Call <see cref="Hold(string)"/> every frame
    /// while at the station: the first call claims, the rest re-assert and pick up a HUD that came back with a new
    /// scene. A release is holder-wide, so a group destroyed with its HUD is dropped as well; release your own holder
    /// only. Known limit: without Y4NGZUI nothing records vanilla's targetAlpha writes during the hold, so the
    /// hand-back is the pre-hold target.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates. Allocation-free.</para>
    /// </summary>
    public static class StationHudHold
    {
        /// <summary>The fade both ways, in unscaled seconds.</summary>
        public const float FadeSeconds = 0.18f;

        /// <summary>
        /// Claims or re-asserts every stock HUD element group but Tooltips of <c>HUDManager.Instance</c> under
        /// <paramref name="holder"/>, alpha 0, fading over <see cref="FadeSeconds"/>. Call every frame while at the
        /// station. No-op without a HUD or with a null or empty holder.
        /// </summary>
        public static void Hold(string holder) => Hold(HUDManager.Instance, holder, FadeSeconds);

        /// <summary>
        /// Drops every claim <paramref name="holder"/> has, fading back over <see cref="FadeSeconds"/>. Safe when
        /// nothing is held. No-op with a null or empty holder.
        /// </summary>
        public static void Release(string holder) => Release(holder, FadeSeconds);

        /// <summary>
        /// Drops every claim <paramref name="holder"/> has at once: reset, scene reload, teardown. Safe when nothing
        /// is held. No-op with a null or empty holder.
        /// </summary>
        public static void ReleaseNow(string holder) => Release(holder, 0f);

        /// <summary>
        /// Whether <paramref name="holder"/> holds any stock element group of the live HUD. False without a HUD (its
        /// groups went with its scene; <see cref="Release(string)"/> still drops the registry's leftover claims) or with
        /// a null or empty holder.
        /// </summary>
        public static bool IsHeld(string holder)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null || string.IsNullOrEmpty(holder))
                return false;

            return IsElementHeld(hud.Inventory, holder)
                || IsElementHeld(hud.Chat, holder)
                || IsElementHeld(hud.PlayerInfo, holder)
                || IsElementHeld(hud.InstabilityCounter, holder)
                || IsElementHeld(hud.Clock, holder)
                || IsElementHeld(hud.Compass, holder);
        }

        /// <summary>
        /// <see cref="Hold(string)"/> on <paramref name="hud"/> with the fade given: the driver and test seam. A fade of
        /// 0 (or a negative, NaN or infinite value) hides at once. No-op without a HUD or with a null or empty holder.
        /// </summary>
        internal static void Hold(HUDManager hud, string holder, float fadeSeconds)
        {
            if (hud == null || string.IsNullOrEmpty(holder))
                return;

            HoldElement(hud.Inventory, holder, fadeSeconds);
            HoldElement(hud.Chat, holder, fadeSeconds);
            HoldElement(hud.PlayerInfo, holder, fadeSeconds);
            HoldElement(hud.InstabilityCounter, holder, fadeSeconds);
            HoldElement(hud.Clock, holder, fadeSeconds);
            HoldElement(hud.Compass, holder, fadeSeconds);
        }

        /// <summary>
        /// <see cref="Release(string)"/> with the fade given; 0 (or a negative, NaN or infinite value) hands back at
        /// once. No-op with a null or empty holder.
        /// </summary>
        internal static void Release(string holder, float fadeSeconds)
        {
            if (string.IsNullOrEmpty(holder))
                return;

            HudSuppressionRegistry.ReleaseAll(holder, fadeSeconds);
        }

        private static void HoldElement(HUDElement element, string holder, float fadeSeconds)
        {
            if (element == null)
                return;

            CanvasGroup group = element.canvasGroup;
            if (group == null)
                return;

            // The overload without a floor: a full hide, and it drops any floor this holder asked for before.
            HudSuppressionRegistry.Suppress(group, holder, element, fadeSeconds);
        }

        private static bool IsElementHeld(HUDElement element, string holder)
        {
            if (element == null)
                return false;

            CanvasGroup group = element.canvasGroup;
            return group != null && HudSuppressionRegistry.IsHeldBy(group, holder);
        }
    }
}
