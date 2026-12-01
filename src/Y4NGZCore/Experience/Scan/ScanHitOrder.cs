using System;

namespace Y4NGZCompany.Experience.Scan
{
    /// <summary>Tells <see cref="ScanHitOrder"/> which hits to move to the front.</summary>
    internal interface IScanHitPriority<T>
    {
        bool IsPriority(T hit);
    }

    /// <summary>
    /// Reorders the first hits of a scan cast so the priority ones are kept when a cap cuts the rest. Engine-free.
    /// </summary>
    internal static class ScanHitOrder
    {
        /// <summary>
        /// When <paramref name="count"/> exceeds <paramref name="keep"/>, moves the priority hits among the first
        /// <paramref name="count"/> entries of <paramref name="hits"/> to the front, in place: the first
        /// <paramref name="keep"/> priority hits in array order go first and every other hit follows in its original
        /// order. It stops asking <paramref name="host"/> once <paramref name="keep"/> priority hits are found and
        /// never touches an element at or past <paramref name="count"/>. With <paramref name="count"/> not above
        /// <paramref name="keep"/> nothing is read or moved. Returns the number of priority hits now at the front.
        /// </summary>
        internal static int MovePriorityFirst<T>(T[] hits, int count, int keep, IScanHitPriority<T> host)
        {
            if (count <= keep)
                return 0;

            int write = 0;
            for (int i = 0; i < count && write < keep; i++)
            {
                if (!host.IsPriority(hits[i]))
                    continue;

                if (i != write)
                {
                    T hit = hits[i];
                    Array.Copy(hits, write, hits, write + 1, i - write);
                    hits[write] = hit;
                }

                write++;
            }

            return write;
        }
    }
}
