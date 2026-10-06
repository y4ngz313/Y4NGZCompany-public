using System;
using System.Collections.Generic;

namespace Y4NGZCore.Modules.Monitor
{
    /// <summary>
    /// "Is this thing already being driven by a monitor owner?" — asked about a renderer, a
    /// material or any other engine object, answered by whoever is driving it.
    ///
    /// <para><b>Why this is separate from <see cref="MonitorArbiter"/>.</b> A lease names a
    /// <em>surface</em>; this names an individual object on the wall. A feature scanning the
    /// monitor wall for paintable screens has to skip the ones another feature is already
    /// painting, and it cannot tell by looking — the test is "does that material name or texture
    /// name match the set this owner writes", which only the owner knows. The arbiter must not
    /// learn that test, because the moment it does it stops being feature-neutral.</para>
    ///
    /// <para><b>What it replaces.</b> A direct call from the ship-layout side into the monitor
    /// takeover's internals to reuse its claim-recognition list. That was the one hard call
    /// across a boundary the DLL split has to cut, and duplicating the list on the other side
    /// would have let the two copies drift silently — the scanner would double-own a material
    /// the owner reasserts every frame, and the two would fight on screen.</para>
    ///
    /// <para><b>Absent probe:</b> <see cref="IsClaimed"/> reads false. Correct rather than merely
    /// safe: with no owner installed, nothing on the wall is claimed, and a scanner is free to
    /// paint what it finds.</para>
    ///
    /// <para>A probe is called from presentation code that scans the wall, so it must be cheap
    /// and must not throw. One that throws is reported once and treated as "not claimed" — the
    /// scanner carries on rather than skipping every screen.</para>
    /// </summary>
    public static class MonitorClaimProbes
    {
        private static readonly object Gate = new object();

        private static readonly List<KeyValuePair<string, Func<object, bool>>> Probes =
            new List<KeyValuePair<string, Func<object, bool>>>();

        /// <summary>
        /// Registers <paramref name="probe"/> under <paramref name="ownerId"/>, replacing any
        /// probe already registered under that ID. Returns false for a blank ID or a null probe.
        /// </summary>
        public static bool Register(string ownerId, Func<object, bool> probe)
        {
            if (string.IsNullOrWhiteSpace(ownerId) || probe == null)
                return false;

            string owner = ownerId.Trim();

            lock (Gate)
            {
                for (int i = 0; i < Probes.Count; i++)
                {
                    if (!string.Equals(Probes[i].Key, owner, StringComparison.Ordinal))
                        continue;

                    Probes[i] = new KeyValuePair<string, Func<object, bool>>(owner, probe);
                    return true;
                }

                Probes.Add(new KeyValuePair<string, Func<object, bool>>(owner, probe));
            }

            return true;
        }

        /// <summary>Withdraws <paramref name="ownerId"/>'s probe. A no-op when none is registered.</summary>
        public static void Unregister(string ownerId)
        {
            if (string.IsNullOrWhiteSpace(ownerId))
                return;

            string owner = ownerId.Trim();

            lock (Gate)
            {
                for (int i = Probes.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(Probes[i].Key, owner, StringComparison.Ordinal))
                        Probes.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// True when any registered owner claims <paramref name="target"/>. False for null, and
        /// false when nothing is registered.
        /// </summary>
        public static bool IsClaimed(object target) => TryGetClaimant(target, out _);

        /// <summary>
        /// <see cref="IsClaimed"/> plus which owner said so — the first to answer, which is
        /// enough because a second claimant on the same object would already be the bug.
        /// </summary>
        public static bool TryGetClaimant(object target, out string ownerId)
        {
            ownerId = string.Empty;
            if (target == null)
                return false;

            KeyValuePair<string, Func<object, bool>>[] snapshot;
            lock (Gate)
            {
                if (Probes.Count == 0)
                    return false;

                // Snapshot under the lock, call outside it: a probe runs arbitrary owner code
                // and must not be able to deadlock a registration behind a wall scan.
                snapshot = Probes.ToArray();
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                bool claimed;
                try
                {
                    claimed = snapshot[i].Value(target);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        $"monitor.claimProbe.{snapshot[i].Key}",
                        $"[MonitorArbiter] Claim probe '{snapshot[i].Key}' threw: " +
                        $"{ex.GetType().Name}: {ex.Message}. Treating the target as unclaimed.");
                    continue;
                }

                if (!claimed)
                    continue;

                ownerId = snapshot[i].Key;
                return true;
            }

            return false;
        }

        /// <summary>Number of registered probes. Diagnostics and tests only.</summary>
        public static int ProbeCount
        {
            get { lock (Gate) return Probes.Count; }
        }

        /// <summary>
        /// Forgets every probe. For off-engine regression harnesses; the shipped runtime never
        /// calls it, because a probe belongs to its owner's plugin lifetime.
        /// </summary>
        public static void ResetForTests()
        {
            lock (Gate)
                Probes.Clear();
        }
    }
}
