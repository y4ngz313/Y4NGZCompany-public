using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S4): the notification cards are drawn by a theme package, but their lanes sit
    /// under the shared HUD canvas the generic polish passes recolor (a panel root's every text, a
    /// stats ancestor walk). This decides whether a node is inside one of the renderer's lane roots
    /// so those passes can skip it. Engine-free so the rows can drive it on plain nodes.
    /// </summary>
    internal static class NotificationSubtree
    {
        // Far deeper than any HUD hierarchy; a parent function that loops cannot hang the caller.
        private const int MaxDepth = 64;

        /// <summary>
        /// True when <paramref name="node"/> or one of its ancestors is <paramref name="rootA"/> or
        /// <paramref name="rootB"/> (by reference; a null root matches nothing).
        /// </summary>
        internal static bool Contains<T>(T node, T rootA, T rootB, Func<T, T> parentOf) where T : class
        {
            if (rootA == null && rootB == null)
                return false;

            T current = node;
            for (int depth = 0; current != null && depth < MaxDepth; depth++)
            {
                if (ReferenceEquals(current, rootA) || ReferenceEquals(current, rootB))
                    return true;
                current = parentOf(current);
            }
            return false;
        }
    }
}
