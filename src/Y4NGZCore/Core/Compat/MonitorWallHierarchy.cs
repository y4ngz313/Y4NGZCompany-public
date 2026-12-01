using System;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>One transform of a scene hierarchy, as <see cref="MonitorWallHierarchy"/> walks it.</summary>
    internal interface IMonitorWallNode<TNode> where TNode : struct, IMonitorWallNode<TNode>
    {
        /// <summary>False above the root and for a destroyed object.</summary>
        bool Exists { get; }

        string Name { get; }

        TNode Parent { get; }
    }

    /// <summary>Whether a transform sits under the ship's monitor wall. No scene access.</summary>
    internal static class MonitorWallHierarchy
    {
        internal const string WallName = "MonitorWall";

        /// <summary>
        /// True when a node named <see cref="WallName"/> under <paramref name="comparison"/>
        /// is an ancestor of <paramref name="node"/>, or the node itself when
        /// <paramref name="includeSelf"/> is set. A node that does not exist is under nothing.
        /// </summary>
        internal static bool IsUnderWall<TNode>(TNode node, bool includeSelf, StringComparison comparison)
            where TNode : struct, IMonitorWallNode<TNode>
        {
            TNode current = includeSelf || !node.Exists ? node : node.Parent;
            for (; current.Exists; current = current.Parent)
            {
                if (string.Equals(current.Name, WallName, comparison)) return true;
            }
            return false;
        }
    }
}
