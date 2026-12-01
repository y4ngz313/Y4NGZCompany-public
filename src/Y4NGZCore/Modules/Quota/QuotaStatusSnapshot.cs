using System;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// The host's quota facts for the Player Menu's Employee File: the quota the crew is working toward (completed
    /// quotas + 1), its <c>[Quota N] Name</c>, and what completing it unlocks and grants, as a count and the reward
    /// screen's lines joined by <c>", "</c>. The money, the profit quota and the days left are not here: every peer
    /// holds them live in vanilla's <c>TimeOfDay</c>.
    ///
    /// <para><b>Writer.</b> Y4NGZMonitorTakeover alone. The host publishes from its own game and config every 5 s; a
    /// client publishes each valid message the host sends. It is cleared when the crew is fired, when this peer
    /// disconnects and when a new lobby registers its messages, so a new lobby reads nothing until its host
    /// publishes.</para>
    ///
    /// <para><b>Binding.</b> A soft dependency (Y4NGZUpgrades) binds <see cref="TryRead"/> by name: the type by its
    /// full name, then <c>GetMethod</c> with the seven exact by-ref parameter types, after checking
    /// <see cref="ProtocolVersion"/>. The values are primitives and strings, so no type crosses the boundary.</para>
    ///
    /// <para>Main thread only.</para>
    /// </summary>
    public static class QuotaStatusSnapshot
    {
        /// <summary>Bumped only for a breaking change to <see cref="TryRead"/>.</summary>
        public const int ProtocolVersion = 1;

        private static bool _published;
        private static int _quota;
        private static string _quotaName = string.Empty;
        private static bool _showsNext;
        private static int _unlockCount;
        private static string _unlocks = string.Empty;
        private static int _grantCount;
        private static string _grants = string.Empty;

        /// <summary>
        /// The published facts: <paramref name="quota"/> is the quota the crew is working toward (1 or more) and
        /// <paramref name="quotaName"/> its section's name (blank: none). <paramref name="showsNext"/> is false when
        /// completing it unlocks and grants nothing worth listing; then both counts are 0 and both lists blank.
        /// False with (0, "", false, 0, "", 0, "") when nothing is published. The strings are never null.
        /// </summary>
        public static bool TryRead(
            out int quota, out string quotaName, out bool showsNext,
            out int unlockCount, out string unlocks, out int grantCount, out string grants)
        {
            quota = _quota;
            quotaName = _quotaName;
            showsNext = _showsNext;
            unlockCount = _unlockCount;
            unlocks = _unlocks;
            grantCount = _grantCount;
            grants = _grants;
            return _published;
        }

        /// <summary>
        /// Replaces the facts. A quota below 1 reads 1, a negative count reads 0 and a null text reads blank.
        /// </summary>
        internal static void Publish(
            int quota, string quotaName, bool showsNext,
            int unlockCount, string unlocks, int grantCount, string grants)
        {
            _quota = Math.Max(1, quota);
            _quotaName = quotaName ?? string.Empty;
            _showsNext = showsNext;
            _unlockCount = Math.Max(0, unlockCount);
            _unlocks = unlocks ?? string.Empty;
            _grantCount = Math.Max(0, grantCount);
            _grants = grants ?? string.Empty;
            _published = true;
        }

        /// <summary>Drops the facts; <see cref="TryRead"/> is false until the next <see cref="Publish"/>.</summary>
        internal static void Clear()
        {
            _published = false;
            _quota = 0;
            _quotaName = string.Empty;
            _showsNext = false;
            _unlockCount = 0;
            _unlocks = string.Empty;
            _grantCount = 0;
            _grants = string.Empty;
        }
    }
}
