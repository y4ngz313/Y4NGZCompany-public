using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Y4NGZCore.Diagnostics
{
    /// <summary>How long a <see cref="LogGate.Once"/> key stays spent.</summary>
    public enum LogScope
    {
        /// <summary>Until <see cref="LogGate.ClearRound"/>: the next ship-ready-to-land or disconnect.</summary>
        Round,

        /// <summary>Until the game closes.</summary>
        Session,
    }

    /// <summary>
    /// Dedupe and rate limit for log lines on paths that repeat: per-frame code, per-tick retries,
    /// per-call facades. The caller keeps its own logger and asks the gate whether to write:
    /// <c>if (LogGate.Once("Contracted.Assets.missing." + name)) ContractsBootstrap.Log.LogWarning(...)</c>.
    ///
    /// <para>Every plugin shares one key space, so a key starts with its package tag. A blank key
    /// is never deduplicated: swallowing a line nobody can re-enable is worse than a repeat.</para>
    ///
    /// <para>Core calls <see cref="ClearRound"/> on <c>RoundEvent.ShipReadyToLand</c> and
    /// <c>RoundEvent.Disconnected</c>. Thread-safe.</para>
    /// </summary>
    public static class LogGate
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<string> RoundKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> SessionKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, double> LastEvery = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>
        /// Test seam: replaces the stopwatch as <see cref="Every"/>'s clock, in seconds. Null in
        /// the shipped runtime.
        /// </summary>
        internal static Func<double> SecondsSourceForTests { get; set; }

        /// <summary>
        /// True the first time <paramref name="key"/> is asked for in <paramref name="scope"/>,
        /// false after that until the scope ends.
        /// </summary>
        public static bool Once(string key, LogScope scope = LogScope.Round)
        {
            if (string.IsNullOrEmpty(key))
                return true;

            lock (Gate)
                return (scope == LogScope.Session ? SessionKeys : RoundKeys).Add(key);
        }

        /// <summary>
        /// True the first time <paramref name="key"/> is asked for, then only once
        /// <paramref name="seconds"/> have passed since the last true. <see cref="ClearRound"/>
        /// re-arms it.
        /// </summary>
        public static bool Every(string key, double seconds)
        {
            if (string.IsNullOrEmpty(key))
                return true;

            Func<double> source = SecondsSourceForTests;
            double now = source == null ? Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency : source();
            lock (Gate)
            {
                if (LastEvery.TryGetValue(key, out double last) && now - last < seconds)
                    return false;

                LastEvery[key] = now;
                return true;
            }
        }

        /// <summary>Re-arms every Round key and every <see cref="Every"/> key. Session keys stay spent.</summary>
        public static void ClearRound()
        {
            lock (Gate)
            {
                RoundKeys.Clear();
                LastEvery.Clear();
            }
        }

        /// <summary>Test hook: forget every key in both scopes and the clock seam.</summary>
        internal static void ResetForTests()
        {
            lock (Gate)
            {
                RoundKeys.Clear();
                SessionKeys.Clear();
                LastEvery.Clear();
            }

            SecondsSourceForTests = null;
        }
    }
}
