using UnityEngine;

#if Y4NGZ_LOCAL_HUD_HOST
namespace Y4NGZ.Compatibility
#else
namespace Y4NGZCore.Modules.Hud
#endif
{
    /// <summary>
    /// Sets a canvas node's place among its siblings outright: the same place from any start position, above or below,
    /// and no move when the node already sits there. Inside one canvas, sibling order is draw order. Both nodes share
    /// one parent.
    /// </summary>
    internal static class CanvasSiblingOrder
    {
        /// <summary>Puts <paramref name="node"/> immediately below <paramref name="anchor"/>: the sibling drawn just before it.</summary>
        internal static void PlaceBelow(Transform node, Transform anchor)
        {
            int n = anchor.GetSiblingIndex();
            int d = node.GetSiblingIndex();
            if (d != n - 1)
                node.SetSiblingIndex(d < n ? n - 1 : n);
        }

        /// <summary>Puts <paramref name="node"/> immediately above <paramref name="anchor"/>: the sibling drawn just after it.</summary>
        internal static void PlaceAbove(Transform node, Transform anchor)
        {
            int n = anchor.GetSiblingIndex();
            int d = node.GetSiblingIndex();
            if (d != n + 1)
                node.SetSiblingIndex(d < n ? n : n + 1);
        }

        /// <summary>Puts <paramref name="node"/> last among its siblings: drawn after every one.</summary>
        internal static void PlaceLast(Transform node)
        {
            Transform parent = node.parent;
            if (parent != null && node.GetSiblingIndex() != parent.childCount - 1)
                node.SetAsLastSibling();
        }
    }
}
