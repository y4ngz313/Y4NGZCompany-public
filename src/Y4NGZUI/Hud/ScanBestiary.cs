using System;
using System.Collections.Generic;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (K2): which creatures a threat tag names, engine-free so ScanRendererRegression runs the real rule. Vanilla
    /// adds a creature's <c>creatureScanID</c> to <c>Terminal.scannedEnemyIDs</c> on its first scan
    /// (<c>HUDManager.AttemptScanNewCreature</c>, on the frame an element takes the node; the host adds it at once), so
    /// the list alone would name a species on the very scan that discovers it. The overlay therefore records each id
    /// that scan adds (<see cref="MarkDiscovered"/>) and clears the set on the next accepted ping (<see cref="Clear"/>):
    /// a species discovered by the current scan reads <c>UNKNOWN ENTITY</c> until then, and its name from that ping on.
    /// <para>Client-local and read-only toward the game: the list is never written. Main-thread only; one fixed array
    /// of <see cref="Capacity"/> ids, no allocation.</para>
    /// </summary>
    internal static class ScanBestiary
    {
        /// <summary>The most ids one scan records; a further one drops the oldest.</summary>
        internal const int Capacity = 16;

        private static readonly int[] Discovered = new int[Capacity];
        private static int _count;

        /// <summary>
        /// Records that the current scan discovered <paramref name="creatureScanID"/>. A negative id (no creature)
        /// or one already recorded changes nothing; with <see cref="Capacity"/> ids recorded the oldest is dropped.
        /// </summary>
        internal static void MarkDiscovered(int creatureScanID)
        {
            if (creatureScanID < 0 || IsDiscovered(creatureScanID))
                return;

            if (_count == Capacity)
            {
                Array.Copy(Discovered, 1, Discovered, 0, Capacity - 1);
                _count--;
            }

            Discovered[_count++] = creatureScanID;
        }

        /// <summary>Forgets every recorded id: an accepted ping starts a new scan.</summary>
        internal static void Clear()
        {
            _count = 0;
        }

        /// <summary>
        /// The creature's name may show: <paramref name="creatureScanID"/> is negative (no creature id), there is no
        /// list (<paramref name="scannedEnemyIDs"/> null: no terminal, so a name is never hidden), or the list holds the
        /// id and the current scan did not discover it.
        /// </summary>
        internal static bool IsKnown(int creatureScanID, List<int> scannedEnemyIDs)
        {
            return creatureScanID < 0
                || scannedEnemyIDs == null
                || (scannedEnemyIDs.Contains(creatureScanID) && !IsDiscovered(creatureScanID));
        }

        private static bool IsDiscovered(int creatureScanID)
        {
            for (int i = 0; i < _count; i++)
            {
                if (Discovered[i] == creatureScanID)
                    return true;
            }

            return false;
        }
    }
}
