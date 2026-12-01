using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 (D4): how <see cref="HudAttachmentBase"/> destroys one component the theme owns. A
    /// component on the theme's own chrome (an owned <see cref="Transform"/> or <see cref="GameObject"/>,
    /// or anything under one) waits for Unity's deferred Destroy with that chrome. A component the theme
    /// added to one of the consumer's objects goes with DestroyImmediate, so the theme that attaches next
    /// in the same frame can add its own: a CanvasGroup only queued for destruction makes that
    /// AddComponent return null.
    ///
    /// <para><b>Teardown defers.</b> Unity refuses DestroyImmediate, logging an error and keeping the
    /// component, on an object its destroy walk has already reached ("Destroying object multiple
    /// times") or that SetActive(false) is deactivating ("Cannot destroy Component while GameObject is
    /// being activated or deactivated"). Both kinds of object are inactive in the hierarchy. So a
    /// consumer object inactive in the hierarchy defers too, unless the theme package changed since
    /// attach: then this dispose is a theme switch, the next theme attaches right after it, and the
    /// object is one the consumer hid, such as a scrap card between cards.</para>
    ///
    /// <para>Engine-free apart from Transform identity and IsChildOf: <c>GlobalUiToggleRegression</c>
    /// links this file (row T2-R6).</para>
    /// </summary>
    internal static class HudOwnedRelease
    {
        /// <summary>
        /// True when an owned component on <paramref name="host"/> goes with DestroyImmediate; false when
        /// it waits for the deferred Destroy. <paramref name="chrome"/> holds the owned chrome's transforms;
        /// a destroyed entry counts for nothing.
        /// </summary>
        internal static bool DestroysAtOnce(
            Transform host, List<Transform> chrome, bool hostActiveInHierarchy, bool themeChanged)
        {
            if (!hostActiveInHierarchy && !themeChanged)
                return false;
            for (int i = 0; i < chrome.Count; i++)
            {
                Transform owned = chrome[i];
                if (owned != null && host.IsChildOf(owned))
                    return false;
            }
            return true;
        }
    }
}
