using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// The ordered per-frame pump every Y4NGZ feature ticks through, and the ordered shutdown
    /// every one of them tears down through.
    ///
    /// <para><b>The problem it solves.</b> Each plugin has its own host and its own
    /// <c>LateUpdate</c>, and the order across hosts would be decided by
    /// Unity's script execution order — effectively the BepInEx load order. Features register
    /// here with a declared slot (see <see cref="ModuleTickOrder"/>) instead, and whichever host
    /// pumps the registry runs them in the declared order regardless of how many hosts exist or
    /// which one won the load race.</para>
    ///
    /// <para><b>Stable sort, always.</b> Two subscribers at the same order value run in
    /// registration order, never in some hash order that varies per process. The registry
    /// keeps a monotonically increasing sequence per subscriber and sorts on
    /// <c>(order, sequence)</c>, so the sequence is what makes an equal-order pair
    /// reproducible.</para>
    ///
    /// <para><b>One subscriber's exception never skips the rest.</b> A throwing tick is
    /// caught, warned once per subscriber, and the pump continues with the next slot. A pump
    /// that unwound would stop every later entry each frame a feature earlier in the table
    /// threw.</para>
    ///
    /// <para><b>Teardown is the same machinery, scoped per owner.</b> Each feature registers
    /// its own shutdown at its own slot and under its own assembly identity;
    /// <see cref="RunTeardown"/> runs and latches the owners the calling host names, so the
    /// second caller (a host's OnDestroy racing a plugin's OnDestroy) is a no-op. A
    /// process-wide latch would be wrong with several hosts, where the first host to die would
    /// tear down the other plugins and then silence their own OnDestroy — see
    /// <c>_tornDownOwners</c>.</para>
    ///
    /// <para><b>Not thread-safe, by design.</b> Everything here is called from the Unity main
    /// thread — registrations at plugin Awake, the pump from LateUpdate, teardown from
    /// OnDestroy. Adding a lock would buy nothing and would make a re-entrant registration
    /// during a tick deadlock instead of merely being deferred.</para>
    /// </summary>
    public static class ModuleTickRegistry
    {
        private sealed class Entry
        {
            internal string Owner;
            internal int Order;
            internal long Sequence;
            internal string Label;
            internal Action Callback;
            internal bool Faulted;

            // Cost in the current perf window, in timestamp ticks; the perf report reads and
            // clears it every window.
            internal long WindowTicks;
            internal long WindowMaxTicks;
        }

        private static readonly List<Entry> _ticks = new List<Entry>();
        private static readonly List<Entry> _teardowns = new List<Entry>();

        /// <summary>
        /// Which owners have already torn down. Per owner, not one process-wide bool.
        ///
        /// <para><b>Why.</b> A single latch is silently wrong with several hosts. Each
        /// plugin has its own host GameObject and its own <c>OnDestroy</c>; with one latch the
        /// first host to die would run <em>every</em> plugin's shutdown — tearing down
        /// plugins that are still alive and still ticking — and the other hosts'
        /// <c>OnDestroy</c> would then find the latch set and do nothing. Both halves of that
        /// are bugs, and neither produces an error.</para>
        /// </summary>
        private static readonly HashSet<string> _tornDownOwners = new HashSet<string>(StringComparer.Ordinal);

        private static long _nextSequence;
        private static bool _ticksSorted = true;
        private static bool _teardownsSorted = true;

        /// <summary>
        /// Owner (the plugin GUID a subscriber registered under) to the sink for that owner's
        /// warnings. <c>CorePlugin</c> binds it to each plugin's own log source; unset in the
        /// off-engine harness, where warnings are dropped.
        /// </summary>
        internal static Func<string, Action<string>> SinkForOwner { get; set; }

        // The perf window. Y4NGZPerformance bills every subscriber to whichever host's
        // LateUpdate pumped the registry first, so a playtest log cannot say which subscriber
        // costs what; the registry is the only place that sees each call, so it measures them.
        private const long PerfWindowSeconds = 10;
        private const long PerfReportCooldownSeconds = 30;
        private const double PerfReportThresholdMsPerFrame = 0.25;
        private const double PerfListThresholdMsPerFrame = 0.02;

        private static bool _perfWindowOpen;
        private static long _perfWindowStart;
        private static int _perfWindowFrames;
        private static bool _perfHasReported;
        private static long _perfLastReport;

        /// <summary>
        /// Test seam: replaces <see cref="Stopwatch.GetTimestamp"/> as the pump's clock. Null in
        /// the shipped runtime, which then calls the stopwatch directly.
        /// </summary>
        internal static Func<long> TimestampSourceForTests { get; set; }

        /// <summary>
        /// Test seam: ticks per second of <see cref="TimestampSourceForTests"/>. Zero or less
        /// means <see cref="Stopwatch.Frequency"/>.
        /// </summary>
        internal static long TimestampFrequencyForTests { get; set; }

        /// <summary>
        /// True once every owner that registered a shutdown has torn down. Ask
        /// <see cref="HasOwnerTornDown"/> for one owner.
        /// </summary>
        public static bool HasTornDown
        {
            get
            {
                for (int i = 0; i < _teardowns.Count; i++)
                {
                    if (!_tornDownOwners.Contains(_teardowns[i].Owner))
                        return false;
                }

                return _teardowns.Count > 0 || _tornDownOwners.Count > 0;
            }
        }

        /// <summary>True once <paramref name="owner"/>'s shutdown has run.</summary>
        public static bool HasOwnerTornDown(string owner) =>
            owner != null && _tornDownOwners.Contains(owner);

        /// <summary>
        /// The <c>frameToken</c> of the last <see cref="Tick(int)"/> that actually ran, so a
        /// second host pumping the same frame is a no-op. Initialised to a value no real
        /// <c>Time.frameCount</c> takes, so the very first pump is never swallowed.
        /// </summary>
        private static int _lastTickedFrame = int.MinValue;

        /// <summary>
        /// Register a per-frame callback at <paramref name="order"/> — use a constant from
        /// <see cref="ModuleTickOrder"/>. <paramref name="owner"/> is the registering
        /// assembly's identity (a <see cref="ModuleHarmonyIds"/> constant);
        /// <paramref name="label"/> names the subscriber in diagnostics. Returns false only for
        /// a null callback.
        /// </summary>
        public static bool RegisterTick(string owner, int order, string label, Action callback)
        {
            return Add(_ticks, owner, order, label, callback, ref _ticksSorted);
        }

        /// <summary>
        /// Register a shutdown callback at <paramref name="order"/>, belonging to
        /// <paramref name="owner"/>. Runs in ascending order, once, when that owner tears down.
        ///
        /// <para>The owner is required rather than optional because the thing it prevents is
        /// invisible: an unowned shutdown would run on whichever host happened to die first.</para>
        /// </summary>
        public static bool RegisterTeardown(string owner, int order, string label, Action callback)
        {
            return Add(_teardowns, owner, order, label, callback, ref _teardownsSorted);
        }

        private static bool Add(
            List<Entry> into, string owner, int order, string label, Action callback, ref bool sorted)
        {
            if (callback == null)
                return false;

            // A torn-down owner may not re-register. RunTeardown removes an
            // owner's entries when it runs, and this is the other half of that: without it, a
            // late registration from a plugin that has already shut down would reappear in the
            // pump and be ticked by a SURVIVING host, against exactly the dismantled state the
            // teardown just finished dismantling.
            //
            // Refused rather than accepted-then-ignored, and false rather than a throw: `false`
            // is already this method's answer for "did not register" (a null callback), no
            // shipped call site branches on it, and a throw during shutdown would propagate into
            // a host's OnDestroy. Nothing in the shipped runtime registers after its own
            // teardown - teardown runs on host OnDestroy and on application quit - so in practice
            // this is a guard against a future bug, not a behaviour anyone depends on.
            //
            // ResetForTests clears the latch, so a harness that tears down and re-registers is
            // unaffected.
            if (!string.IsNullOrEmpty(owner) && _tornDownOwners.Contains(owner))
                return false;

            into.Add(new Entry
            {
                Owner = string.IsNullOrEmpty(owner) ? "<unowned>" : owner,
                Order = order,
                Sequence = _nextSequence++,
                Label = string.IsNullOrEmpty(label) ? "<unlabelled>" : label,
                Callback = callback,
            });

            sorted = false;
            return true;
        }

        /// <summary>
        /// Run every registered tick in <c>(order, registration sequence)</c>, but at most once
        /// per distinct <paramref name="frameToken"/>. Returns how many ran without throwing, and
        /// <c>0</c> for a repeat call within the same frame.
        ///
        /// <para><b>Why this overload exists.</b> Every plugin's host owns its own plugin's
        /// lifetime, and every one of them has to pump — a host that did not would stop ticking
        /// the moment the plugin that does pump is not installed. But <see cref="Tick()"/> runs
        /// <em>every</em> registered subscriber, not just the caller's own: all subscribers run
        /// in one <see cref="ModuleTickOrder"/> sequence regardless of which host's frame reached
        /// them, and per-owner pumping would give that ordering back to Unity's script execution
        /// order. So every host pumps the whole list, and the list must run once.</para>
        ///
        /// <para>Without this de-duplication the hosts would run every subscriber
        /// <em>twice</em> per frame — the ship-systems tick, the quota tick and the gameplay-UI
        /// publish, all doubled, silently.</para>
        ///
        /// <para><paramref name="frameToken"/> is any value that changes exactly once per frame;
        /// callers pass <c>UnityEngine.Time.frameCount</c>. It is a parameter rather than read
        /// here because this type is plain BCL so the off-engine harness can execute it, and
        /// naming an engine type would end that.</para>
        ///
        /// <para>Not thread-safe, deliberately: every caller is a Unity <c>LateUpdate</c>, which
        /// is the main thread by definition, and the rest of this registry makes the same
        /// assumption.</para>
        /// </summary>
        public static int Tick(int frameToken)
        {
            if (_lastTickedFrame == frameToken)
                return 0;

            _lastTickedFrame = frameToken;
            return Tick();
        }

        /// <summary>
        /// Run every registered tick in <c>(order, registration sequence)</c>. Returns how many
        /// ran without throwing.
        ///
        /// <para>Unconditional: no frame de-duplication. This is the harness's entry point and
        /// the honest meaning of "run the pump now". A shipped host must call
        /// <see cref="Tick(int)"/> instead — see there for why.</para>
        /// </summary>
        public static int Tick()
        {
            EnsureSorted(_ticks, ref _ticksSorted);

            // One timestamp between consecutive calls, so each call is billed the span
            // from the previous call's end to its own end. Teardown is never timed.
            long before = ReadTimestamp();
            if (!_perfWindowOpen)
            {
                _perfWindowOpen = true;
                _perfWindowStart = before;
            }

            int ran = 0;
            for (int i = 0; i < _ticks.Count; i++)
            {
                // Captured before Invoke: a subscriber can tear an owner down mid-pump, which
                // compacts _ticks, and the cost still belongs to the entry that just ran.
                Entry entry = _ticks[i];
                if (Invoke(entry, "tick"))
                    ran++;

                long after = ReadTimestamp();
                long spent = after - before;
                before = after;

                entry.WindowTicks += spent;
                if (spent > entry.WindowMaxTicks)
                    entry.WindowMaxTicks = spent;
            }

            _perfWindowFrames++;
            long frequency = TimestampFrequency;
            if (before - _perfWindowStart >= PerfWindowSeconds * frequency)
                ClosePerfWindow(before, frequency);

            return ran;
        }

        private static long TimestampFrequency
        {
            get
            {
                long overridden = TimestampFrequencyForTests;
                return overridden > 0 ? overridden : Stopwatch.Frequency;
            }
        }

        private static long ReadTimestamp()
        {
            Func<long> source = TimestampSourceForTests;
            return source == null ? Stopwatch.GetTimestamp() : source();
        }

        /// <summary>
        /// Close the current perf window at <paramref name="now"/>: emit one line to Core's sink
        /// when a subscriber averaged at least the report threshold per pump pass and the cooldown
        /// has passed, then clear every window accumulator whether or not anything was emitted. A
        /// window over threshold inside the cooldown is dropped.
        ///
        /// <para>Core's sink because the line covers every owner's subscribers.</para>
        /// </summary>
        private static void ClosePerfWindow(long now, long frequency)
        {
            int frames = _perfWindowFrames;
            double msPerTick = 1000.0 / frequency;

            bool overThreshold = false;
            for (int i = 0; i < _ticks.Count; i++)
            {
                if (_ticks[i].WindowTicks * msPerTick / frames >= PerfReportThresholdMsPerFrame)
                {
                    overThreshold = true;
                    break;
                }
            }

            bool cooledDown = !_perfHasReported || now - _perfLastReport >= PerfReportCooldownSeconds * frequency;
            if (overThreshold && cooledDown && SinkForOwner != null)
            {
                _perfHasReported = true;
                _perfLastReport = now;
                WarnOwner(ModuleHarmonyIds.Core,
                    DescribePerfWindow((now - _perfWindowStart) * msPerTick / 1000.0, frames, msPerTick));
            }

            for (int i = 0; i < _ticks.Count; i++)
            {
                _ticks[i].WindowTicks = 0;
                _ticks[i].WindowMaxTicks = 0;
            }

            _perfWindowStart = now;
            _perfWindowFrames = 0;
        }

        private static string DescribePerfWindow(double windowSeconds, int frames, double msPerTick)
        {
            long windowTotal = 0;
            var listed = new List<Entry>();
            for (int i = 0; i < _ticks.Count; i++)
            {
                Entry entry = _ticks[i];
                windowTotal += entry.WindowTicks;
                if (entry.WindowTicks * msPerTick / frames >= PerfListThresholdMsPerFrame)
                    listed.Add(entry);
            }

            listed.Sort(static (a, b) =>
            {
                int byCost = b.WindowTicks.CompareTo(a.WindowTicks);
                return byCost != 0 ? byCost : a.Sequence.CompareTo(b.Sequence);
            });

            CultureInfo invariant = CultureInfo.InvariantCulture;
            var line = new StringBuilder("[ModuleTickRegistry.Perf] window=");
            line.Append(windowSeconds.ToString("F3", invariant)).Append("s frames=")
                .Append(frames.ToString(invariant)).Append(" total=")
                .Append((windowTotal * msPerTick / frames).ToString("F3", invariant)).Append("ms/frame");

            for (int i = 0; i < listed.Count; i++)
            {
                Entry entry = listed[i];
                line.Append("; ")
                    .Append(entry.Owner).Append('/').Append(entry.Label).Append('=')
                    .Append((entry.WindowTicks * msPerTick / frames).ToString("F3", invariant)).Append("ms/frame max=")
                    .Append((entry.WindowMaxTicks * msPerTick).ToString("F3", invariant)).Append("ms");
            }

            return line.ToString();
        }

        /// <summary>
        /// Run the shutdowns belonging to <paramref name="owners"/>, in ascending order, once
        /// per owner. Returns how many ran without throwing.
        ///
        /// <para>Pass the owners the calling host actually owns. Passing none means "every
        /// owner", which is what the off-engine harness does.</para>
        ///
        /// <para>An owner that has already torn down is skipped, so the host's
        /// <c>OnDestroy</c> racing the plugin's safety-net <c>OnDestroy</c> is a no-op the
        /// second time.</para>
        ///
        /// <para><b>A torn-down owner's registrations are removed, not just latched.</b>
        /// With a host per plugin, latching alone is not enough: if the Ship Systems host is
        /// destroyed while Contracted's lives - for example when another mod's
        /// <c>GameObject.Find</c> cleanup destroys a host mid-session - the
        /// survivor's next <see cref="Tick(int)"/> would keep invoking the dead plugin's tick
        /// subscribers, every frame, forever, against state its teardown has just dismantled.
        /// Removal is what makes teardown mean "this owner is gone" rather than "this owner's
        /// shutdown has run".</para>
        ///
        /// <para>Teardown entries are removed too, for the same reason and one more: they have
        /// already run, and the latch that would stop them running twice is per-owner state that
        /// a later <see cref="ResetForTests"/> clears. Removing them means the "already torn
        /// down" answer does not depend on the latch surviving.</para>
        ///
        /// <para>Removal happens <em>after</em> the callbacks run, never while the loop that runs
        /// them is walking the list.</para>
        /// </summary>
        public static int RunTeardown(params string[] owners)
        {
            EnsureSorted(_teardowns, ref _teardownsSorted);

            // No owners named: every owner that has registered anything. Materialised before the
            // loop because Invoke can, through a subscriber, register more.
            var scope = new HashSet<string>(StringComparer.Ordinal);
            if (owners == null || owners.Length == 0)
            {
                for (int i = 0; i < _teardowns.Count; i++)
                    scope.Add(_teardowns[i].Owner);
            }
            else
            {
                for (int i = 0; i < owners.Length; i++)
                {
                    if (!string.IsNullOrEmpty(owners[i]))
                        scope.Add(owners[i]);
                }
            }

            // Latch first, then run. A subscriber that reaches back into this during its own
            // shutdown must see the owner as already torn down rather than re-enter it.
            scope.RemoveWhere(owner => !_tornDownOwners.Add(owner));
            if (scope.Count == 0)
                return 0;

            int ran = 0;
            for (int i = 0; i < _teardowns.Count; i++)
            {
                if (!scope.Contains(_teardowns[i].Owner))
                    continue;

                if (Invoke(_teardowns[i], "teardown"))
                    ran++;
            }

            // Removal happens after the loop above, over the CURRENT list
            // contents - Invoke runs arbitrary subscriber code, so an entry a torn-down owner
            // added during its own shutdown is present by now and is swept out here too, because
            // it belongs to an owner that is gone. Add() refuses any that arrive after this
            // point.
            //
            // RemoveAll rather than an index loop: a subscriber above could have appended, so
            // any index computed before Invoke ran would be stale.
            //
            // On re-entrancy: a subscriber that called RunTeardown from inside its own shutdown
            // would return here to a list the inner call had already compacted. That is
            // unreachable rather than merely unlikely, in both directions - a re-entrant call for
            // the SAME owner is stopped by the per-owner latch above (scope.RemoveWhere leaves it
            // empty and the method returns 0 before running anything), and a call for a DIFFERENT
            // owner cannot come from a host, because each host names only the owners it owns.
            // Noted because "unreachable" here rests on that call-site discipline, not on
            // anything this method enforces.
            _ticks.RemoveAll(entry => scope.Contains(entry.Owner));
            _teardowns.RemoveAll(entry => scope.Contains(entry.Owner));

            return ran;
        }

        private static void EnsureSorted(List<Entry> entries, ref bool sorted)
        {
            if (sorted)
                return;

            // Comparison, not List.Sort's default: List<T>.Sort is introsort and is NOT stable,
            // so equal Order values would come out in an unspecified order. Sequence is the
            // tiebreak that makes an equal-order pair reproducible across runs and machines.
            entries.Sort(static (a, b) =>
            {
                int byOrder = a.Order.CompareTo(b.Order);
                return byOrder != 0 ? byOrder : a.Sequence.CompareTo(b.Sequence);
            });

            sorted = true;
        }

        private static bool Invoke(Entry entry, string phase)
        {
            try
            {
                entry.Callback();
                return true;
            }
            catch (Exception ex)
            {
                if (!entry.Faulted)
                {
                    entry.Faulted = true;
                    string message =
                        $"[Y4NGZ] Module {phase} '{entry.Label}' ({entry.Owner}, order {entry.Order}) threw and was "
                        + $"isolated; later subscribers still ran. First failure: {ex}";
                    WarnOwner(entry.Owner, message);
                }

                return false;
            }
        }

        /// <summary>
        /// Sends <paramref name="message"/> to <paramref name="owner"/>'s sink. No sink drops it.
        /// </summary>
        internal static void WarnOwner(string owner, string message)
        {
            try
            {
                SinkForOwner?.Invoke(owner)?.Invoke(message);
            }
            catch
            {
                // The sink is a logger. If logging the fault faults, there is nowhere left to say
                // so, and the caller must still finish this frame.
            }
        }

        /// <summary>
        /// Test hook: forget every registration, every fault, the teardown latch, the perf
        /// window and cooldown, the clock seams and the owner sink.
        /// </summary>
        public static void ResetForTests()
        {
            _ticks.Clear();
            _teardowns.Clear();
            _nextSequence = 0;
            _ticksSorted = true;
            _teardownsSorted = true;
            _tornDownOwners.Clear();
            _lastTickedFrame = int.MinValue;
            SinkForOwner = null;
            _perfWindowOpen = false;
            _perfWindowStart = 0;
            _perfWindowFrames = 0;
            _perfHasReported = false;
            _perfLastReport = 0;
            TimestampSourceForTests = null;
            TimestampFrequencyForTests = 0;
        }
    }
}
