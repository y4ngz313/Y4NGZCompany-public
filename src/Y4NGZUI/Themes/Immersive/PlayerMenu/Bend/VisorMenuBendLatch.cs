namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The menu bend's record across lives: three integers that outlive the menu. Two are the fault latch, the faulted root's
    /// instance id and the frame that root's attachment was disposed in. Upgrades makes a new menu root on every open and destroys it
    /// on close, disposing the attachment first, so the next bend reads the record when it starts (<see cref="StartsFaulted"/>): the
    /// same root again (a frame flip, a HUD Theme switch away and back, death and back) stays faulted; a new root in the frame the
    /// faulted root's attachment was disposed in (the palette rebuild, which unbinds and rebuilds inside one callback) takes the
    /// record over and stays faulted; a new root in a later frame (a real open) clears it. The third is the root whose ended bend
    /// still waits for its one-shot handler's restore (<see cref="DeferredRoot"/>), so a new bend on that root does not attach under
    /// it. It holds no reference to a menu or a life. A root id of 0 means no record: Unity never gives a live object instance id 0.
    /// Engine-free; allocates nothing.
    /// </summary>
    internal sealed class VisorMenuBendLatch
    {
        /// <summary>The one record the product uses; the rows make their own.</summary>
        internal static readonly VisorMenuBendLatch Shared = new VisorMenuBendLatch();

        private const int NotDisposed = -1;

        /// <summary>The faulted root's instance id; 0 when nothing is latched.</summary>
        internal int Root { get; private set; }

        /// <summary>The frame the latched root's attachment was disposed in; -1 while it is still attached.</summary>
        internal int Frame { get; private set; } = NotDisposed;

        /// <summary>
        /// The root whose ended bend left the rest of its restore (the flat uploads, and from inside scope C the raycaster swap back)
        /// to its one-shot handler, which has not run yet; 0 when none. An attach on that root waits until it ran.
        /// </summary>
        internal int DeferredRoot { get; private set; }

        /// <summary>A fault on the bend of <paramref name="root"/>: that root is latched, its attachment still live.</summary>
        internal void Set(int root)
        {
            Root = root;
            Frame = NotDisposed;
        }

        /// <summary>The attachment of <paramref name="root"/> was disposed in <paramref name="frame"/>; another root leaves the record alone.</summary>
        internal void Disposed(int root, int frame)
        {
            if (Root != 0 && Root == root)
                Frame = frame;
        }

        /// <summary>
        /// Whether a bend starting on <paramref name="root"/> in <paramref name="frame"/> starts faulted: the latched root itself,
        /// or a new root in the latched root's dispose frame, which takes the record over. Any other root clears the record.
        /// </summary>
        internal bool StartsFaulted(int root, int frame)
        {
            if (Root == 0)
                return false;
            if (Root == root)
                return true;
            if (Frame == frame)
            {
                Root = root;
                return true;
            }

            Root = 0;
            Frame = NotDisposed;
            return false;
        }

        /// <summary>The ended bend of <paramref name="root"/> handed the rest of its restore to its one-shot handler.</summary>
        internal void Defer(int root) => DeferredRoot = root;

        /// <summary>The one-shot handler of <paramref name="root"/>'s ended bend runs; a record of another root stays.</summary>
        internal void DeferredRan(int root)
        {
            if (DeferredRoot == root)
                DeferredRoot = 0;
        }
    }
}
