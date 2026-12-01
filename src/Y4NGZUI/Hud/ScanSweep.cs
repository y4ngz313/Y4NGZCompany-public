using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (K1): the Scan prefab's sweep reveal and live tally, engine-free (the caller passes the clock), so
    /// ScanRendererRegression runs the real rules. An accepted ping arms the sweep (<see cref="Arm"/>); it starts on
    /// the frame of the first appear edge after that (vanilla assigns nodes on its 0.25 s scan tick, up to that long
    /// after the ping), or on the first frame past <see cref="ArmWindowSeconds"/> when none comes, so the ring still
    /// plays on an empty scan. A node whose appear edge comes while it runs is held until
    /// <c>start + ScanPrefabRules.SweepDelay(distance)</c>, so near tags appear before far ones, and one whose due time
    /// has passed (or that arrives after the sweep) appears at once. The overlay drops (<see cref="Cancel"/>) a held node
    /// whose slot loses or changes its node, so it never appears; one parked off screen stays held and appears on its
    /// first visible frame once due.
    ///
    /// <para><b>The tally.</b> Vanilla adds a scrap node's <c>scrapValue</c> to <c>HUDManager.totalScrapScanned</c>
    /// when it pairs the node with an element (<c>AssignNodeToUIElement</c>), subtracts it when the node leaves
    /// (<c>NodeIsNotVisible</c>) and zeroes it when no scrap element is left (<c>UpdateScanNodes</c>) or the
    /// elements are disabled (<c>DisableAllScanElements</c>). The node's appear edge comes on that same frame, after
    /// vanilla added it, so the shown value is vanilla's total less the scrap still held: it ticks up as each held
    /// scrap tag appears, never exceeds vanilla's total and equals it once nothing is held. The item count is the
    /// scrap nodes vanilla counted, as far as the drawn slots tell, less the held ones.</para>
    ///
    /// <para>Allocation-free after construction: one array of each per slot, sized once.</para>
    /// </summary>
    internal sealed class ScanSweep
    {
        /// <summary>
        /// #1523 (K1): how long an armed sweep waits for its first node before it starts anyway: vanilla's ping window.
        /// <c>HUDManager.PingScan_performed</c> sets <c>playerPingingScan = 0.3f</c>, and <c>AttemptScanNode</c> assigns
        /// nodes only while <c>playerPingingScan &gt;= 0f</c>.
        /// </summary>
        internal const float ArmWindowSeconds = 0.3f;

        private readonly bool[] _pending;
        private readonly float[] _due;
        private readonly bool[] _pendingScrap;
        private readonly int[] _pendingValue;
        private float _armedAt;
        private bool _armed;
        private float _start;
        private bool _running;

        /// <summary>A sweep over <paramref name="slots"/> slots (the Scan prefab's 16 nodes).</summary>
        internal ScanSweep(int slots)
        {
            int count = Math.Max(0, slots);
            _pending = new bool[count];
            _due = new float[count];
            _pendingScrap = new bool[count];
            _pendingValue = new int[count];
        }

        /// <summary>The slots this sweep holds nodes for.</summary>
        internal int SlotCount => _pending.Length;

        /// <summary>How many nodes wait to appear.</summary>
        internal int PendingCount { get; private set; }

        /// <summary>How many of the waiting nodes are scrap.</summary>
        internal int PendingScrapCount { get; private set; }

        /// <summary>The scrap value the waiting scrap nodes carry.</summary>
        internal int PendingScrapValue { get; private set; }

        /// <summary>True while a sweep is armed or runs (neither stopped nor cleared), or a node still waits.</summary>
        internal bool Active => _armed || _running || PendingCount > 0;

        /// <summary>True from <see cref="Arm"/> until the sweep starts, is stopped or is cleared.</summary>
        internal bool Armed => _armed;

        /// <summary>
        /// An accepted ping at <paramref name="now"/> arms a sweep: it starts with the first node that
        /// <see cref="Schedule"/> sees, or through <see cref="Advance"/> once <see cref="ArmWindowSeconds"/> pass with
        /// none. A ring still running ends; a node still waiting keeps its due time.
        /// </summary>
        internal void Arm(float now)
        {
            _armed = true;
            _armedAt = now;
            _running = false;
        }

        /// <summary>Once per frame: an armed sweep that saw no node within <see cref="ArmWindowSeconds"/> starts at <paramref name="now"/>.</summary>
        internal void Advance(float now)
        {
            if (_armed && now - _armedAt > ArmWindowSeconds)
                Begin(now);
        }

        /// <summary>True from the sweep's start until <c>SweepSeconds</c> later, unless stopped, cleared or armed again.</summary>
        internal bool IsRunning(float now)
        {
            return _running && now - _start <= ScanPrefabRules.SweepSeconds;
        }

        /// <summary>
        /// The ring's progress at <paramref name="now"/>: 0 at the sweep's start to 1 at <c>SweepSeconds</c>, and -1
        /// while no sweep runs (none started, armed but not started yet, ended, stopped or cleared).
        /// </summary>
        internal float Progress(float now)
        {
            if (!_running)
                return -1f;

            float elapsed = now - _start;
            if (!(elapsed <= ScanPrefabRules.SweepSeconds))
                return -1f;
            return elapsed > 0f ? elapsed / ScanPrefabRules.SweepSeconds : 0f;
        }

        /// <summary>
        /// A node's appear edge on <paramref name="slot"/>, <paramref name="distance"/> meters from the eye (negative:
        /// unknown). An armed sweep starts here, at <paramref name="now"/>. True: it appears now (no sweep runs, or its
        /// due time has passed). False: it waits for <see cref="TakeDue"/>, its <paramref name="value"/> held from the
        /// tally when it is <paramref name="scrap"/>. A node the slot still held is dropped first; a slot out of range
        /// appears now.
        /// </summary>
        internal bool Schedule(int slot, float distance, bool scrap, int value, float now)
        {
            if ((uint)slot >= (uint)_pending.Length)
                return true;

            Cancel(slot);
            if (_armed)
                Begin(now);
            if (!IsRunning(now))
                return true;

            float due = _start + ScanPrefabRules.SweepDelay(distance);
            if (!(due > now))
                return true;

            _pending[slot] = true;
            _due[slot] = due;
            PendingCount++;
            if (scrap)
            {
                int held = Math.Max(0, value);
                _pendingScrap[slot] = true;
                _pendingValue[slot] = held;
                PendingScrapCount++;
                PendingScrapValue += held;
            }
            return false;
        }

        /// <summary>True once when <paramref name="slot"/>'s waiting node is due at <paramref name="now"/>: it appears now.</summary>
        internal bool TakeDue(int slot, float now)
        {
            if ((uint)slot >= (uint)_pending.Length || !_pending[slot] || now < _due[slot])
                return false;

            Drop(slot);
            return true;
        }

        /// <summary>True when <paramref name="slot"/> had a waiting node, now dropped: it never appeared, so it plays no Hide.</summary>
        internal bool Cancel(int slot)
        {
            if ((uint)slot >= (uint)_pending.Length || !_pending[slot])
                return false;

            Drop(slot);
            return true;
        }

        /// <summary>
        /// #1523 (K2): true while <paramref name="slot"/>'s node waits for the ring: from a <see cref="Schedule"/> that held
        /// it until <see cref="TakeDue"/> fires, <see cref="Cancel"/> or <see cref="Clear"/> (<see cref="Stop"/> keeps it
        /// waiting, due at once); false for a slot out of range.
        /// </summary>
        internal bool Holds(int slot)
        {
            return (uint)slot < (uint)_pending.Length && _pending[slot];
        }

        /// <summary>
        /// Disarms and ends the sweep (the ring hides) and makes every waiting node due at once, so the next
        /// <see cref="TakeDue"/> for each appears it: the sweep reveal was switched off.
        /// </summary>
        internal void Stop()
        {
            _armed = false;
            _running = false;
            if (PendingCount == 0)
                return;

            for (int i = 0; i < _pending.Length; i++)
            {
                if (_pending[i])
                    _due[i] = float.NegativeInfinity;
            }
        }

        /// <summary>Forgets the arm, the sweep and every waiting node (a new prefab view starts at rest).</summary>
        internal void Clear()
        {
            _armed = false;
            _running = false;
            Array.Clear(_pending, 0, _pending.Length);
            Array.Clear(_pendingScrap, 0, _pendingScrap.Length);
            Array.Clear(_pendingValue, 0, _pendingValue.Length);
            PendingCount = 0;
            PendingScrapCount = 0;
            PendingScrapValue = 0;
        }

        /// <summary>The shown total: vanilla's <c>totalScrapScanned</c> less the scrap still waiting, never below 0.</summary>
        internal int TallyValue(int vanillaTotal)
        {
            return Math.Max(0, vanillaTotal - PendingScrapValue);
        }

        /// <summary>The shown item count: the scrap nodes vanilla counted (<paramref name="countedScrap"/>) less the waiting ones, never below 0.</summary>
        internal int TallyItems(int countedScrap)
        {
            return Math.Max(0, countedScrap - PendingScrapCount);
        }

        private void Begin(float now)
        {
            _armed = false;
            _start = now;
            _running = true;
        }

        private void Drop(int slot)
        {
            _pending[slot] = false;
            PendingCount--;
            if (!_pendingScrap[slot])
                return;

            PendingScrapCount--;
            PendingScrapValue -= _pendingValue[slot];
            _pendingScrap[slot] = false;
            _pendingValue[slot] = 0;
        }
    }
}
