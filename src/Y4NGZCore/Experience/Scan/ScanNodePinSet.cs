using System;

namespace Y4NGZCompany.Experience.Scan
{
    /// <summary>
    /// What <see cref="ScanNodePinSet{T}.Reassert"/> asks of the scan HUD: whether a node still exists, whether it
    /// is in front of the camera, the pass's on-screen set and the scan-element assignments. Main-thread only.
    /// </summary>
    /// <typeparam name="T">The scan node type.</typeparam>
    public interface IScanNodePinHost<in T>
    {
        /// <summary>True while the node still exists; a dead node is dropped from the pin set.</summary>
        bool IsAlive(T node);

        /// <summary>
        /// True when the node is in front of the scan camera. Vanilla places a scan element by the node's viewport x
        /// and y only, so a node behind the camera would be drawn at a mirrored spot.
        /// </summary>
        bool InView(T node);

        /// <summary>True when the node is in this scan pass's on-screen set.</summary>
        bool IsOnScreen(T node);

        /// <summary>Adds the node to this scan pass's on-screen set.</summary>
        void AddOnScreen(T node);

        /// <summary>True when a scan element already shows the node.</summary>
        bool IsAssigned(T node);

        /// <summary>Assigns the node to a free scan element; called only while the node is unassigned.</summary>
        void Assign(T node);
    }

    /// <summary>
    /// Engine-free set of scan nodes pinned on the scan HUD for a lifetime. Main-thread only.
    /// <para>A pin is live while <c>now &lt; pinTime + seconds</c>. Expiry is evaluated lazily by
    /// <see cref="Pin"/> and <see cref="Reassert"/>; nothing ticks. The set holds at most its capacity
    /// (<see cref="DefaultCapacity"/> = 4) of pins: pinning a new node into a full set drops the oldest-pinned
    /// one, and re-pinning a node refreshes its lifetime and makes it the newest.</para>
    /// <para><see cref="Reassert"/> runs once per scan pass and assigns a pin only through
    /// <see cref="IScanNodePinHost{T}.Assign"/>, which in game is vanilla <c>HUDManager.AssignNodeToUIElement</c>,
    /// so every scan renderer draws it. A pin whose node is not <see cref="IScanNodePinHost{T}.InView"/> keeps its
    /// lifetime and its slot but is not re-asserted that pass, so vanilla drops it until the player faces it again.
    /// The owner clears the set on ship leave and scene unload.</para>
    /// <para>#1523 (K2): an entry may carry an owner (<see cref="Pin(T, float, float, object)"/>); the three-argument
    /// <see cref="Pin(T, float, float)"/> pins with no owner. An owner pin never evicts or takes over a node held by
    /// another owner or by an ownerless pin; it takes a free slot, else replaces the oldest pin of its own owner, else
    /// is refused. An entry also carries a sticky <see cref="IsPinOnly"/> flag: <see cref="Reassert"/> sets it when a
    /// pass finds the node outside the host's own on-screen set (only the pin keeps it on the HUD), and a pin or
    /// refresh clears it.</para>
    /// <para>Fixed arrays sized by the constructor; nothing allocates afterwards.</para>
    /// </summary>
    /// <typeparam name="T">The scan node type, compared by reference.</typeparam>
    public sealed class ScanNodePinSet<T> where T : class
    {
        /// <summary>The pin count a set holds unless constructed with another capacity.</summary>
        public const int DefaultCapacity = 4;

        // Ordered oldest-pinned first: index 0 is the eviction candidate, a (re-)pin appends.
        private readonly T[] _nodes;
        private readonly float[] _expiresAt;
        private readonly object[] _owners;
        private readonly bool[] _pinOnly;
        private int _count;

        /// <summary>Creates an empty set holding at most <paramref name="capacity"/> pins.</summary>
        public ScanNodePinSet(int capacity = DefaultCapacity)
        {
            if (capacity < 1)
                throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "A scan pin set holds at least one node.");

            _nodes = new T[capacity];
            _expiresAt = new float[capacity];
            _owners = new object[capacity];
            _pinOnly = new bool[capacity];
        }

        /// <summary>
        /// Pins held, including any whose lifetime ran out since the last <see cref="Pin"/> or
        /// <see cref="Reassert"/>.
        /// </summary>
        public int Count => _count;

        /// <summary>
        /// Pins <paramref name="node"/> until <paramref name="now"/> + <paramref name="seconds"/>. Re-pinning a held
        /// node refreshes its lifetime and makes it the newest; a full set drops its oldest-pinned entry. A
        /// non-positive <paramref name="seconds"/> unpins the node instead. Returns false for a null node or a
        /// non-positive lifetime.
        /// </summary>
        public bool Pin(T node, float now, float seconds)
        {
            if (node == null)
                return false;

            if (!(seconds > 0f))
            {
                Unpin(node);
                return false;
            }

            DropExpired(now);
            int index = IndexOf(node);
            if (index >= 0)
                RemoveAt(index);
            else if (_count == _nodes.Length)
                RemoveAt(0);

            _nodes[_count] = node;
            _expiresAt[_count] = now + seconds;
            _owners[_count] = null;
            _pinOnly[_count] = false;
            _count++;
            return true;
        }

        /// <summary>
        /// #1523 (K2): pins <paramref name="node"/> for <paramref name="owner"/> until <paramref name="now"/> +
        /// <paramref name="seconds"/>. A node the same owner holds is refreshed (newest, <see cref="IsPinOnly"/>
        /// cleared). A node another owner, or an ownerless pin, holds is left alone and false is returned. Otherwise
        /// a free slot is taken; a full set replaces the oldest pin of the same owner; with none, false is returned
        /// and nothing changes. A non-positive <paramref name="seconds"/> releases the owner's own pin of the node
        /// and returns false. Returns false for a null node.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> is null.</exception>
        public bool Pin(T node, float now, float seconds, object owner)
        {
            if (owner == null)
                throw new ArgumentNullException(nameof(owner));
            if (node == null)
                return false;

            DropExpired(now);
            int index = IndexOf(node);
            if (!(seconds > 0f))
            {
                if (index >= 0 && ReferenceEquals(_owners[index], owner))
                    RemoveAt(index);
                return false;
            }

            if (index >= 0)
            {
                if (!ReferenceEquals(_owners[index], owner))
                    return false;
                RemoveAt(index);
            }
            else if (_count == _nodes.Length)
            {
                int oldest = -1;
                for (int i = 0; i < _count; i++)
                {
                    if (ReferenceEquals(_owners[i], owner))
                    {
                        oldest = i;
                        break;
                    }
                }
                if (oldest < 0)
                    return false;
                RemoveAt(oldest);
            }

            _nodes[_count] = node;
            _expiresAt[_count] = now + seconds;
            _owners[_count] = owner;
            _pinOnly[_count] = false;
            _count++;
            return true;
        }

        /// <summary>Releases <paramref name="node"/>. Returns false when it was not held.</summary>
        public bool Unpin(T node)
        {
            int index = IndexOf(node);
            if (index < 0)
                return false;

            RemoveAt(index);
            return true;
        }

        /// <summary>Releases every pin.</summary>
        public void Clear()
        {
            Array.Clear(_nodes, 0, _count);
            Array.Clear(_owners, 0, _count);
            _count = 0;
        }

        /// <summary>True while the set holds <paramref name="node"/>, whether or not its lifetime ran out.</summary>
        public bool IsPinned(T node) => IndexOf(node) >= 0;

        /// <summary>True while the set holds <paramref name="node"/> and its lifetime has not run out at <paramref name="now"/>.</summary>
        public bool IsLive(T node, float now)
        {
            int index = IndexOf(node);
            return index >= 0 && now < _expiresAt[index];
        }

        /// <summary>True while <paramref name="node"/> is held by <paramref name="owner"/> and its lifetime has not run out at <paramref name="now"/>.</summary>
        public bool IsPinnedBy(T node, float now, object owner)
        {
            int index = IndexOf(node);
            return index >= 0 && owner != null && now < _expiresAt[index] && ReferenceEquals(_owners[index], owner);
        }

        /// <summary>
        /// True while the set holds <paramref name="node"/> and the last <see cref="Reassert"/> that saw it found it
        /// outside the host's own on-screen set (only the pin keeps it on the HUD). Sticky until the node is pinned again.
        /// </summary>
        public bool IsPinOnly(T node)
        {
            int index = IndexOf(node);
            return index >= 0 && _pinOnly[index];
        }

        /// <summary>
        /// Drops expired pins and pins whose node is no longer alive, then, for every live pin, latches
        /// <see cref="IsPinOnly"/> when the node is not yet in the host's on-screen set and, for a live pin in view,
        /// puts it on screen when it is missing there and assigns it through <see cref="IScanNodePinHost{T}.Assign"/>
        /// when no scan element shows it. A live pin out of view stays pinned but is neither added on screen nor assigned.
        /// </summary>
        public void Reassert(float now, IScanNodePinHost<T> host)
        {
            if (host == null)
                throw new ArgumentNullException(nameof(host));

            // Back to front, one removal at a time, so a throwing host leaves no duplicate behind.
            for (int i = _count - 1; i >= 0; i--)
            {
                if (!(now < _expiresAt[i]) || !host.IsAlive(_nodes[i]))
                    RemoveAt(i);
            }

            // Re-reads _count: a host callback may release pins.
            for (int i = 0; i < _count; i++)
            {
                T node = _nodes[i];
                if (!host.IsOnScreen(node))
                    _pinOnly[i] = true;
                if (!host.InView(node))
                    continue;
                if (!host.IsOnScreen(node))
                    host.AddOnScreen(node);
                if (!host.IsAssigned(node))
                    host.Assign(node);
            }
        }

        private void DropExpired(float now)
        {
            for (int i = _count - 1; i >= 0; i--)
            {
                if (!(now < _expiresAt[i]))
                    RemoveAt(i);
            }
        }

        private int IndexOf(T node)
        {
            if (node == null)
                return -1;

            for (int i = 0; i < _count; i++)
            {
                if (ReferenceEquals(_nodes[i], node))
                    return i;
            }
            return -1;
        }

        private void RemoveAt(int index)
        {
            _count--;
            for (int i = index; i < _count; i++)
            {
                _nodes[i] = _nodes[i + 1];
                _expiresAt[i] = _expiresAt[i + 1];
                _owners[i] = _owners[i + 1];
                _pinOnly[i] = _pinOnly[i + 1];
            }
            _nodes[_count] = null;
            _owners[_count] = null;
        }
    }
}
