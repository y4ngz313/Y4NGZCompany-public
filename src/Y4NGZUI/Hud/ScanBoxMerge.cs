using System;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #2066 (S3): which Hairline scan boxes merge into one, engine-free so ScanRendererRegression runs the real rule.
    /// Each frame the overlay calls <see cref="Begin"/>, <see cref="Add"/> for every slot whose box draws and
    /// <see cref="Solve"/>, then reads the groups. Two boxes pair when they share a class and a key (the vanilla header,
    /// compared ordinal) and their IoU is above <see cref="JoinIou"/>; a pair that merged stays paired while its IoU is
    /// above <see cref="KeepIou"/>, so a box hovering at the threshold does not flicker. Groups are the connected sets of
    /// pairs. The group's representative is its member with the lowest <c>order</c> (the appear sequence), the lower slot
    /// on a tie; the union box and the member list belong to it. A pair's state is one bit per slot pair
    /// (<see cref="Capacity"/> slots, one <see cref="ushort"/> a slot); a pair holding a slot that is not added this
    /// frame keeps its state, and so does the slot's <see cref="Absorbed"/> answer, unless the slot's last group still
    /// has a member added this frame (the slot left it alone and reads absorbed). Everything is allocated at
    /// construction.
    /// </summary>
    internal sealed class ScanBoxMerge
    {
        /// <summary>The slots it tracks, the Scan prefab's node pool.</summary>
        internal const int Capacity = 16;

        /// <summary>A pair that has not merged merges above this IoU.</summary>
        internal const float JoinIou = 0.6f;

        /// <summary>A merged pair stays merged while its IoU is above this.</summary>
        internal const float KeepIou = 0.5f;

        // Bit j of _paired[i] (and bit i of _paired[j]): the pair merged on the last solve that saw both.
        private readonly ushort[] _paired = new ushort[Capacity];
        private readonly bool[] _present = new bool[Capacity];
        private readonly Vector2[] _min = new Vector2[Capacity];
        private readonly Vector2[] _max = new Vector2[Capacity];
        private readonly int[] _class = new int[Capacity];
        private readonly string[] _key = new string[Capacity];
        private readonly int[] _order = new int[Capacity];
        private readonly int[] _parent = new int[Capacity];
        private readonly int[] _best = new int[Capacity];
        private readonly int[] _rep = new int[Capacity];
        private readonly int[] _count = new int[Capacity];
        private readonly int[] _members = new int[Capacity * Capacity];
        private readonly Vector2[] _unionMin = new Vector2[Capacity];
        private readonly Vector2[] _unionMax = new Vector2[Capacity];
        private readonly ushort[] _mask = new ushort[Capacity];
        private readonly ushort[] _nextMask = new ushort[Capacity];
        private readonly int[] _version = new int[Capacity];
        // Whether the slot was a member other than its group's representative on the last solve that added it.
        private readonly bool[] _absorbed = new bool[Capacity];

        /// <summary>Starts a frame: no slot is added yet and every output reads as empty until <see cref="Solve"/>.</summary>
        internal void Begin()
        {
            for (int i = 0; i < Capacity; i++)
            {
                _present[i] = false;
                _key[i] = null;
                _rep[i] = -1;
                _count[i] = 0;
            }
        }

        /// <summary>
        /// Adds a slot's box (<paramref name="min"/> and <paramref name="max"/>, any one unit), its <paramref name="classId"/>,
        /// its merge <paramref name="key"/> (the vanilla header) and its <paramref name="order"/> (the appear sequence,
        /// lower first). A slot outside 0..<see cref="Capacity"/> is ignored.
        /// </summary>
        internal void Add(int slot, Vector2 min, Vector2 max, int classId, string key, int order)
        {
            if ((uint)slot >= Capacity)
                return;

            _present[slot] = true;
            _min[slot] = min;
            _max[slot] = max;
            _class[slot] = classId;
            _key[slot] = key;
            _order[slot] = order;
        }

        /// <summary>Forgets every pair of <paramref name="slot"/> and its <see cref="Absorbed"/> answer: its node changed, so no merge carries over.</summary>
        internal void Forget(int slot)
        {
            if ((uint)slot >= Capacity)
                return;

            _paired[slot] = 0;
            _absorbed[slot] = false;
            ushort keep = (ushort)~(1 << slot);
            for (int i = 0; i < Capacity; i++)
                _paired[i] &= keep;
        }

        /// <summary>Forgets every pair and every <see cref="Absorbed"/> answer (a view change, a round reset).</summary>
        internal void Clear()
        {
            Array.Clear(_paired, 0, Capacity);
            Array.Clear(_absorbed, 0, Capacity);
        }

        /// <summary>Tests every pair of the added slots, forms the groups and fills the outputs.</summary>
        internal void Solve()
        {
            for (int i = 0; i < Capacity; i++)
                _parent[i] = i;

            for (int i = 0; i < Capacity; i++)
            {
                if (!_present[i])
                    continue;

                for (int j = i + 1; j < Capacity; j++)
                {
                    if (!_present[j])
                        continue;

                    bool join = false;
                    if (_class[i] == _class[j] && string.Equals(_key[i], _key[j], StringComparison.Ordinal))
                    {
                        float iou = Iou(_min[i], _max[i], _min[j], _max[j]);
                        join = (_paired[i] & (1 << j)) != 0 ? iou > KeepIou : iou > JoinIou;
                    }

                    if (join)
                    {
                        _paired[i] |= (ushort)(1 << j);
                        _paired[j] |= (ushort)(1 << i);
                        Union(i, j);
                    }
                    else
                    {
                        _paired[i] &= (ushort)~(1 << j);
                        _paired[j] &= (ushort)~(1 << i);
                    }
                }
            }

            // The representative of a group: the lowest order, the lowest slot on a tie (slots run upward, so a strict
            // comparison keeps the earlier one).
            for (int i = 0; i < Capacity; i++)
                _best[i] = -1;
            for (int i = 0; i < Capacity; i++)
            {
                if (!_present[i])
                    continue;

                int root = Find(i);
                if (_best[root] < 0 || _order[i] < _order[_best[root]])
                    _best[root] = i;
            }

            Array.Clear(_nextMask, 0, Capacity);
            ushort added = 0;
            for (int i = 0; i < Capacity; i++)
            {
                if (!_present[i])
                    continue;

                added |= (ushort)(1 << i);
                int rep = _best[Find(i)];
                _rep[i] = rep;
                _absorbed[i] = rep != i;
                int at = _count[rep]++;
                _members[rep * Capacity + at] = i;
                _nextMask[rep] |= (ushort)(1 << i);
                if (at == 0)
                {
                    _unionMin[rep] = _min[i];
                    _unionMax[rep] = _max[i];
                }
                else
                {
                    _unionMin[rep] = new Vector2(Math.Min(_unionMin[rep].x, _min[i].x), Math.Min(_unionMin[rep].y, _min[i].y));
                    _unionMax[rep] = new Vector2(Math.Max(_unionMax[rep].x, _max[i].x), Math.Max(_unionMax[rep].y, _max[i].y));
                }
            }

            // A slot not added this frame whose last group still has a member added this frame left that group: the
            // remaining members draw it, so the slot draws nothing. When the whole group is gone nobody is added and the
            // slot keeps its answer.
            for (int i = 0; i < Capacity; i++)
            {
                if (!_present[i] && (_mask[i] & added) != 0)
                    _absorbed[i] = true;

                if (_nextMask[i] == _mask[i])
                    continue;

                _mask[i] = _nextMask[i];
                _version[i]++;
            }
        }

        /// <summary>The representative of the group <paramref name="slot"/> belongs to (itself when alone), -1 when it was not added.</summary>
        internal int RepresentativeOf(int slot) => (uint)slot < Capacity ? _rep[slot] : -1;

        /// <summary>
        /// Whether <paramref name="slot"/> is absorbed into another slot's box: the answer of the last <see cref="Solve"/>
        /// that added it, or true once the slot is not added while a member of its last group still is (it left alone and
        /// the rest draw the group). A slot not added while its whole group is gone keeps its answer until
        /// <see cref="Forget"/> or <see cref="Clear"/>, so a pile that leaves at once draws one box through its hide;
        /// false outside the pool.
        /// </summary>
        internal bool Absorbed(int slot) => (uint)slot < Capacity && _absorbed[slot];

        /// <summary>How many slots the group of representative <paramref name="rep"/> holds, itself included; 0 for a slot that is not one.</summary>
        internal int MemberCount(int rep) => (uint)rep < Capacity ? _count[rep] : 0;

        /// <summary>The <paramref name="index"/>th member of <paramref name="rep"/>'s group, lowest slot first; -1 out of range.</summary>
        internal int Member(int rep, int index)
        {
            return (uint)rep < Capacity && (uint)index < (uint)_count[rep] ? _members[rep * Capacity + index] : -1;
        }

        /// <summary>The lower corner of the union of <paramref name="rep"/>'s members' boxes.</summary>
        internal Vector2 UnionMin(int rep) => (uint)rep < Capacity ? _unionMin[rep] : default;

        /// <summary>The upper corner of the union of <paramref name="rep"/>'s members' boxes.</summary>
        internal Vector2 UnionMax(int rep) => (uint)rep < Capacity ? _unionMax[rep] : default;

        /// <summary>
        /// A number that changes when <paramref name="rep"/>'s member set changes (a member joins or leaves, the slot
        /// becomes or stops being a representative) and at no other time, so the caller rebuilds the group's text on it.
        /// </summary>
        internal int Version(int rep) => (uint)rep < Capacity ? _version[rep] : 0;

        /// <summary>
        /// Intersection area over union area of two boxes; 0 when either has no area.
        /// </summary>
        internal static float Iou(Vector2 minA, Vector2 maxA, Vector2 minB, Vector2 maxB)
        {
            float areaA = (maxA.x - minA.x) * (maxA.y - minA.y);
            float areaB = (maxB.x - minB.x) * (maxB.y - minB.y);
            if (!(areaA > 0f) || !(areaB > 0f))
                return 0f;

            float width = Math.Min(maxA.x, maxB.x) - Math.Max(minA.x, minB.x);
            float height = Math.Min(maxA.y, maxB.y) - Math.Max(minA.y, minB.y);
            if (!(width > 0f) || !(height > 0f))
                return 0f;

            float intersection = width * height;
            return intersection / (areaA + areaB - intersection);
        }

        private int Find(int slot)
        {
            while (_parent[slot] != slot)
            {
                _parent[slot] = _parent[_parent[slot]];
                slot = _parent[slot];
            }

            return slot;
        }

        private void Union(int a, int b)
        {
            int rootA = Find(a);
            int rootB = Find(b);
            if (rootA != rootB)
                _parent[rootB] = rootA;
        }
    }
}
