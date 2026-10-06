using System;
using System.Collections.Generic;

namespace Y4NGZCore.Modules
{
    /// <summary>
    /// The log seam for the neutral module-contract layer.
    ///
    /// <c>Y4NGZCore.CoreDiagnostics</c> is the log seam for the shared *facility* layer and it
    /// reaches BepInEx and Unity directly. The contract layer deliberately does not: every type
    /// under <c>Y4NGZCore.Modules</c> is plain BCL so the off-engine regression harnesses under
    /// <c>tests/</c> can compile and execute the real sources rather than a copy. Routing the
    /// handful of warnings through a settable delegate is what keeps that true.
    ///
    /// <para><b>Absent sink:</b> with no <see cref="WarningSink"/> installed every warning is
    /// dropped silently. <c>CorePlugin.Awake</c> installs one that forwards to
    /// <c>CoreDiagnostics.Log</c>, so in a real profile the warnings land in the BepInEx log;
    /// off-engine they are simply not emitted, which is the intended behaviour.</para>
    /// </summary>
    public static class ModuleDiagnostics
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<string> SeenKeys = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Receives contract-layer warning text. Set once at plugin startup. A sink that throws
        /// is swallowed — diagnostics must never be the reason a registration or a notification
        /// fails.
        /// </summary>
        public static Action<string> WarningSink { get; set; }

        /// <summary>Emits <paramref name="message"/> to <see cref="WarningSink"/>, if any.</summary>
        public static void Warn(string message)
        {
            Action<string> sink = WarningSink;
            if (sink == null || string.IsNullOrEmpty(message))
                return;

            try
            {
                sink(message);
            }
            catch
            {
                // A broken log sink is not worth failing a caller over, and re-entering the
                // sink to report it would be the same bug twice.
            }
        }

        /// <summary>
        /// Emits <paramref name="message"/> the first time this <paramref name="key"/> is seen,
        /// and never again for the lifetime of the process (or until
        /// <see cref="ResetForTests"/>). Returns true when it emitted.
        ///
        /// <para><b>Why this exists.</b> Several consumer facades are called from presentation
        /// code that runs every frame — the objective list feeding the ship monitor row, the
        /// noise report at a Harmony patch site, the presentation surfaces. A provider that
        /// throws there throws on every single call, and an undeduplicated warning would emit
        /// sixty times a second: it would bury the first, genuinely useful line, and the logging
        /// itself would cost more than the failure. One line per distinct failure site says
        /// everything the second line would.</para>
        ///
        /// <para>Keys are call-site identifiers, not message text — <c>"noise.report"</c>, not
        /// the formatted exception — so a provider that fails with a different exception each
        /// call still reports once. Choose a key per site, and keep the varying detail in
        /// <paramref name="message"/>.</para>
        ///
        /// <para>Thread-safe. A blank key falls through to <see cref="Warn"/> undeduplicated,
        /// because silently swallowing a warning nobody can re-enable is worse than a repeat.</para>
        /// </summary>
        public static bool WarnOnce(string key, string message)
        {
            if (string.IsNullOrEmpty(message))
                return false;

            if (string.IsNullOrEmpty(key))
            {
                Warn(message);
                return true;
            }

            lock (Gate)
            {
                if (!SeenKeys.Add(key))
                    return false;
            }

            Warn(message);
            return true;
        }

        /// <summary>
        /// True when <paramref name="key"/> has already been warned about. Diagnostics and
        /// tests only.
        /// </summary>
        public static bool HasWarned(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;

            lock (Gate)
                return SeenKeys.Contains(key);
        }

        /// <summary>
        /// Number of distinct keys warned about so far. Diagnostics and tests only.
        /// </summary>
        public static int DistinctWarningKeyCount
        {
            get { lock (Gate) return SeenKeys.Count; }
        }

        /// <summary>
        /// Forgets every <see cref="WarnOnce"/> key and clears the sink. For off-engine
        /// regression harnesses that need each case to observe its own warnings; the shipped
        /// runtime never calls it, because forgetting the keys is what the dedupe exists to
        /// prevent.
        /// </summary>
        public static void ResetForTests()
        {
            WarningSink = null;
            lock (Gate)
                SeenKeys.Clear();
        }
    }
}
