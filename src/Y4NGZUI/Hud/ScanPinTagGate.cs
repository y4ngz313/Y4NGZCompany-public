using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (K2): which Scan prefab tags hold-to-pin's markers stand in for, engine-free (the caller passes the clock),
    /// so ScanRendererRegression runs the real rule. While a node's pin alone keeps it on the scan (pin-only) its tag is
    /// suppressed and its marker draws; once that ends the tag stays suppressed for <see cref="PinReturnSeconds"/> more,
    /// then shows again on its first visible frame (<see cref="TakeReturn"/>, where the overlay plays its appear).
    /// <see cref="HidesTag"/> is the overlay's hide edge: a shown tag hides when its node is unassigned or its marker
    /// takes over, unless the sweep still holds it.
    /// <para>Allocation-free after construction: one array of each per node, sized once.</para>
    /// </summary>
    internal sealed class ScanPinTagGate
    {
        /// <summary>
        /// How long a tag stays suppressed after its marker last stood in for it: one vanilla scan pass
        /// (<c>HUDManager.AssignNewNodes</c> runs every 0.25 s) and a frame, so a node only the pin kept is dropped
        /// before its tag could flash back.
        /// </summary>
        internal const float PinReturnSeconds = 0.3f;

        private readonly bool[] _marked;
        private readonly float[] _returnAt;

        /// <summary>A gate over <paramref name="nodeCount"/> nodes (the Scan prefab's 16).</summary>
        internal ScanPinTagGate(int nodeCount)
        {
            int count = Math.Max(0, nodeCount);
            _marked = new bool[count];
            _returnAt = new float[count];
        }

        /// <summary>Node <paramref name="node"/>'s slot got a new node: no marker stood in for its tag.</summary>
        internal void Reset(int node)
        {
            if ((uint)node < (uint)_marked.Length)
                _marked[node] = false;
        }

        /// <summary>No marker stood in for any tag.</summary>
        internal void Clear()
        {
            Array.Clear(_marked, 0, _marked.Length);
        }

        /// <summary>
        /// Once per frame for each node: <paramref name="pinOnly"/> (its pin alone keeps it on the scan) marks the node
        /// and keeps its tag suppressed until <see cref="PinReturnSeconds"/> after <paramref name="now"/>. True while a
        /// marked node is before that time; false for a node out of range.
        /// </summary>
        internal bool Suppressed(int node, bool pinOnly, float now)
        {
            if ((uint)node >= (uint)_marked.Length)
                return false;

            if (pinOnly)
            {
                _marked[node] = true;
                _returnAt[node] = now + PinReturnSeconds;
            }
            return _marked[node] && now < _returnAt[node];
        }

        /// <summary>
        /// The node's tag is <paramref name="visible"/> this frame: true, once, when a marker stood in for it since it
        /// last showed (its tag appears again), which clears the mark; false while it is not visible (the mark stays).
        /// </summary>
        internal bool TakeReturn(int node, bool visible)
        {
            if (!visible || (uint)node >= (uint)_marked.Length || !_marked[node])
                return false;

            _marked[node] = false;
            return true;
        }

        /// <summary>
        /// The hide edge of a tag not visible this frame: it was <paramref name="shownLastFrame"/>, was not
        /// <paramref name="dropped"/> (a held tag whose slot lost its node never appeared, so it plays no Hide), and its
        /// node is <paramref name="unassigned"/> or its marker took over (<paramref name="suppressed"/>) while the sweep
        /// does not hold it (<paramref name="heldBySweep"/>).
        /// </summary>
        internal static bool HidesTag(bool shownLastFrame, bool dropped, bool unassigned, bool suppressed, bool heldBySweep)
        {
            return !dropped && shownLastFrame && (unassigned || (suppressed && !heldBySweep));
        }
    }
}
