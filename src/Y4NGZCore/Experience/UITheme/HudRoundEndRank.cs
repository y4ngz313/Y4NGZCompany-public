using System;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The current round-end XP entry's rank detail: the signed gain, the rank tier, the next rank, the XP left to it,
    /// whether the rank rose, and the level the provider's own XP bar shows. Every <see cref="HudRoundEndVanillaSource"/>
    /// reads it into <see cref="HudRoundEndState.RankGain"/>, <see cref="HudRoundEndState.RankTier"/>,
    /// <see cref="HudRoundEndState.RankNext"/>, <see cref="HudRoundEndState.RankRemaining"/>,
    /// <see cref="HudRoundEndState.RankPromoted"/>, <see cref="HudRoundEndState.RankLevel"/>,
    /// <see cref="HudRoundEndState.RankLevelXp"/> and <see cref="HudRoundEndState.RankLevelSpan"/> on its report read
    /// and every poll; nothing here raises an event.
    ///
    /// <para><b>Two slots.</b> Core's own glue records vanilla's entry when <c>HUDManager.SetPlayerLevel</c> runs. A
    /// plugin that levels players itself (Y4NGZUpgrades, which skips <c>SetPlayerLevel</c>) states its entry with
    /// <see cref="Publish"/>; that entry outranks vanilla's until <see cref="Clear"/>. Vanilla has no level: only
    /// <see cref="PublishLevel"/> states one, and <see cref="Clear"/> forgets it. Core empties both slots when the ship
    /// leaves (before any entry of that round), when the ship resets after a firing and on a local disconnect.</para>
    ///
    /// <para><b>Binding.</b> The arguments are primitives so a soft dependency binds <see cref="Publish"/>,
    /// <see cref="Clear"/> and, on its own, <see cref="PublishLevel"/> by name (<c>Type.GetType</c> plus
    /// <c>GetMethod</c>) and checks <see cref="ProtocolVersion"/> first; a provider without <see cref="PublishLevel"/>
    /// keeps the rest. Modelled on Y4NGZCompany's <c>PerformanceReportXpAmounts</c> (a protocol version and static
    /// primitive methods that Y4NGZUpgrades' <c>CompanyReportXpBridge</c> binds by name) and on Core's reflection-bound
    /// UITheme types (<see cref="HudSurfaceSlot"/>, bound by Y4NGZUpgrades' <c>UITheme/OptionalHudSurfaces.cs</c>).</para>
    ///
    /// <para>Main thread only. Client-local presentation; nothing here replicates.</para>
    /// </summary>
    public static class HudRoundEndRank
    {
        /// <summary>Bumped only for a breaking change to <see cref="Publish"/> or <see cref="Clear"/>.</summary>
        public const int ProtocolVersion = 1;

        // The provider's entry (Publish), which outranks vanilla's.
        private static bool _published;
        private static int _publishedGain;
        private static int _publishedTier = -1;
        private static string _publishedNext;
        private static int _publishedRemaining = -1;
        private static bool _publishedPromoted;

        // Vanilla's entry (SetVanilla): the rank before the gain, so the tier can follow the rank text.
        private static bool _captured;
        private static int _capturedGain;
        private static int _capturedTier = -1;
        private static int _capturedBeforeTier = -1;
        private static string _capturedBeforeName;
        private static string _capturedNext;
        private static int _capturedRemaining = -1;
        private static bool _capturedPromoted;

        // The provider's level (PublishLevel): the 1-based level, the XP inside it and its width; -1, -1, 0 when unknown.
        private static int _level = -1;
        private static int _levelXp = -1;
        private static int _levelSpan;

        /// <summary>
        /// States another plugin's values for the current round-end XP entry; they replace vanilla's for that entry
        /// until <see cref="Clear"/> or the round boundary. <paramref name="gain"/> is signed; <paramref name="tier"/>
        /// is the index of the rank the XP page shows (-1 unknown); <paramref name="next"/> names the next rank (blank:
        /// none); <paramref name="remaining"/> is the XP left to it (-1 unknown); <paramref name="promoted"/> is true
        /// when this entry raised the rank. A negative tier or remaining reads as -1.
        /// </summary>
        public static void Publish(int gain, int tier, string next, int remaining, bool promoted)
        {
            _published = true;
            _publishedGain = gain;
            _publishedTier = Unknown(tier);
            _publishedNext = Name(next);
            _publishedRemaining = Unknown(remaining);
            _publishedPromoted = promoted;
        }

        /// <summary>
        /// States the level the provider's own XP bar shows right now. <paramref name="level"/>: 1-based (below 1 =
        /// unknown). <paramref name="levelXp"/>: the XP inside that level (below 0 = unknown; above a known
        /// <paramref name="levelSpan"/> it reads as the span, the level full). <paramref name="levelSpan"/>: the level's
        /// width in XP (below 1 = the level has no next one: the bar shows full and the counter shows the total). Call
        /// as often as the bar moves; it only stores three ints. <see cref="Clear"/> and Core's round boundary
        /// (ShipLeave, ResetShip, Disconnect) forget it.
        /// </summary>
        public static void PublishLevel(int level, int levelXp, int levelSpan)
        {
            _level = level < 1 ? -1 : level;
            _levelSpan = levelSpan < 1 ? 0 : levelSpan;
            _levelXp = _levelSpan > 0 && levelXp > _levelSpan ? _levelSpan : Unknown(levelXp);
        }

        /// <summary>
        /// Drops the values <see cref="Publish"/> and <see cref="PublishLevel"/> stated; vanilla's entry, if any, shows
        /// again, with no level.
        /// </summary>
        public static void Clear()
        {
            _published = false;
            _publishedGain = 0;
            _publishedTier = -1;
            _publishedNext = null;
            _publishedRemaining = -1;
            _publishedPromoted = false;
            _level = -1;
            _levelXp = -1;
            _levelSpan = 0;
        }

        /// <summary>
        /// Vanilla's entry, recorded by <c>HudRoundEndVanillaRankCapture</c>: <paramref name="beforeTier"/> and
        /// <paramref name="beforeName"/> are the rank before the gain, <paramref name="tier"/> the rank after it.
        /// </summary>
        internal static void SetVanilla(int gain, int beforeTier, string beforeName, int tier, string next, int remaining, bool promoted)
        {
            _captured = true;
            _capturedGain = gain;
            _capturedBeforeTier = Unknown(beforeTier);
            _capturedBeforeName = beforeName;
            _capturedTier = Unknown(tier);
            _capturedNext = Name(next);
            _capturedRemaining = Unknown(remaining);
            _capturedPromoted = promoted;
        }

        /// <summary>Empties both slots at a round boundary; called by Core's Harmony glue only.</summary>
        internal static void ResetEntry()
        {
            Clear();
            _captured = false;
            _capturedGain = 0;
            _capturedTier = -1;
            _capturedBeforeTier = -1;
            _capturedBeforeName = null;
            _capturedNext = null;
            _capturedRemaining = -1;
            _capturedPromoted = false;
        }

        /// <summary>
        /// The entry a source shows while the XP page's rank text reads <paramref name="displayedLabel"/>: the
        /// published one, else vanilla's, else none (0, -1, null, -1, false). Vanilla's tier follows the text: the
        /// rank before the gain while the text still names it, the rank after it otherwise. Allocation-free.
        /// </summary>
        internal static void Read(string displayedLabel, out int gain, out int tier, out string next, out int remaining, out bool promoted)
        {
            if (_published)
            {
                gain = _publishedGain;
                tier = _publishedTier;
                next = _publishedNext;
                remaining = _publishedRemaining;
                promoted = _publishedPromoted;
                return;
            }

            if (_captured)
            {
                gain = _capturedGain;
                // Vanilla flips the rank text when the animated XP crosses the boundary (HUDManager.cs:2943-2952).
                tier = _capturedBeforeName != null && string.Equals(displayedLabel, _capturedBeforeName, StringComparison.Ordinal)
                    ? _capturedBeforeTier
                    : _capturedTier;
                next = _capturedNext;
                remaining = _capturedRemaining;
                promoted = _capturedPromoted;
                return;
            }

            gain = 0;
            tier = -1;
            next = null;
            remaining = -1;
            promoted = false;
        }

        /// <summary>The level <see cref="PublishLevel"/> stated, else -1, -1, 0. Allocation-free.</summary>
        internal static void ReadLevel(out int level, out int levelXp, out int levelSpan)
        {
            level = _level;
            levelXp = _levelXp;
            levelSpan = _levelSpan;
        }

        private static int Unknown(int value) => value < 0 ? -1 : value;

        private static string Name(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
