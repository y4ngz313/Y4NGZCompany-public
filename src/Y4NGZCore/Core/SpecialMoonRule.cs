using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace Y4NGZCompany.Core
{
    /// <summary>Why <see cref="SpecialMoonRule"/> counts a moon as special; several can hold at once.</summary>
    [Flags]
    public enum SpecialMoonReason
    {
        None = 0,
        /// <summary><c>SelectableLevel.spawnEnemiesAndScrap</c> is false.</summary>
        NonSpawning = 1,
        /// <summary>The level lists dungeon flows and none of them can be rolled (every rarity is 0 or less).</summary>
        NoInterior = 2,
        /// <summary>A scrap drop-off desk was seen on the moon while the ship was landed there.</summary>
        DropOffDesk = 4,
        /// <summary>The moon is named in the Ship Systems <c>Special Moons</c> list.</summary>
        Configured = 8,
    }

    /// <summary>
    /// #1760 D1: the one special-moon test the custom terminal's MOONS page and Contracted's
    /// assignment gate share, so a moon listed among the special moons never gets a contract.
    ///
    /// <para>A moon is special when it spawns no enemies or scrap, when it has no interior (it
    /// lists dungeon flows and none can be rolled; an empty list is not special, because vanilla
    /// then generates its default flow), when a scrap drop-off desk was seen on it while the ship
    /// was landed there, or when its name is in the configured list. A <c>-Name</c> entry in that
    /// list demotes the moon whatever else holds.</para>
    ///
    /// <para>No network state and no patches. Only the level data agrees on every peer: a desk
    /// sighting exists only on a peer that was present for the landing (a late joiner has none),
    /// and the configured list is each machine's own Ship Systems setting. So a client does not
    /// decide the host's assignment from its own full rule: Contracted carries the host's verdict
    /// in its assignment snapshot (<c>MoonContractState.IsNoContractLevel</c>), which LethalCCTV
    /// reads through its ContractsBridge. Before the first snapshot, or without Contracted, a peer
    /// falls back to its own full rule. The full rule also serves the MOONS grouping and the
    /// host's assignment roll. Main thread only, like the Unity objects it reads.</para>
    ///
    /// <para>#1760 F1: the configured list may name a moon by its route noun. Ship Systems records
    /// every route noun its terminal resolves (<see cref="RememberRouteNoun"/>, from its catalogue
    /// discovery and its <c>Terminal.Start</c> postfix), and a call without a noun matches the
    /// remembered one, so Contracted's roll, which has only the level, reads the same noun the
    /// MOONS page passes. Without Ship Systems there is no configured list, so the memory only
    /// matters when Ship Systems is loaded; a roll before the first route discovery of the process
    /// (a lobby's first roll can run inside <c>StartOfRound.Start</c>, before <c>Terminal.Start</c>)
    /// sees no noun, while planet-name entries still match.</para>
    /// </summary>
    public static class SpecialMoonRule
    {
        // A desk is only observable on the moon under a landed ship. Positive sightings are kept by
        // levelID for the rest of the session (one StartOfRound instance), so the moon stays special
        // in orbit. Each landing is probed once, keyed on (levelID, gameStats.daysSpent): a later
        // day on the same moon is a new landing and probes again.
        private static readonly HashSet<int> DeskLevelIds = new HashSet<int>();
        // Raw planet name or noun -> list key. Names repeat on every catalogue build, so after a
        // name's first sight a lookup costs a hash and allocates nothing.
        private static readonly Dictionary<string, string> NormalizedNames = new Dictionary<string, string>(StringComparer.Ordinal);
        private const int NormalizedNameCacheLimit = 512;

        private static HashSet<string> _included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static Func<bool> _deskProbe = ProbeDropOffDesk;
        private static object _deskSession;
        private static int _probedLevelId = -1;
        private static int _probedDay = -1;
        // levelID -> list key of the route noun Ship Systems last resolved for it. Never cleared:
        // level IDs and the terminal's keyword assets outlive every lobby, and each discovery
        // replaces the entry.
        private static readonly Dictionary<int, string> RouteNounKeys = new Dictionary<int, string>();

        /// <summary>
        /// Replaces the configured override list (Ship Systems <c>Special Moons</c> text:
        /// comma-separated names, <c>-Name</c> excludes, a planet-number prefix such as
        /// <c>71 </c> is ignored, case-insensitive). Null or empty clears it.
        /// </summary>
        public static void Configure(string specialMoonsConfig)
        {
            var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(specialMoonsConfig))
            {
                foreach (string raw in specialMoonsConfig.Split(','))
                {
                    string token = raw.Trim();
                    bool remove = token.StartsWith("-", StringComparison.Ordinal);
                    string key = NormalizeName(remove ? token.Substring(1) : token);
                    if (key.Length == 0)
                        continue;
                    if (remove)
                        excluded.Add(key);
                    else
                        included.Add(key);
                }
            }

            _included = included;
            _excluded = excluded;
        }

        /// <summary>True when <paramref name="level"/> is special and not excluded; false for null. Without a route noun the remembered one (<see cref="RememberRouteNoun"/>) is matched.</summary>
        public static bool IsSpecial(SelectableLevel level) => Classify(level, null) != SpecialMoonReason.None;

        /// <summary>As <see cref="IsSpecial(SelectableLevel)"/>; <paramref name="routeNoun"/> is matched against the configured list too.</summary>
        public static bool IsSpecial(SelectableLevel level, string routeNoun) => Classify(level, routeNoun) != SpecialMoonReason.None;

        /// <summary>
        /// True when <paramref name="level"/> spawns nothing or has no interior, the reasons read
        /// from the level data alone. No desk probe, no configured list and no <c>-Name</c>
        /// exclusion, so every peer gives the same answer: a late joiner has no desk sighting, and
        /// each machine's list may differ from the host's. False for null.
        /// </summary>
        public static bool IsSpecialByLevelData(SelectableLevel level) =>
            level != null && LevelDataReasons(level) != SpecialMoonReason.None;

        /// <summary>
        /// Records <paramref name="routeNoun"/> as the route noun of <paramref name="level"/>,
        /// replacing the one recorded before; null or empty forgets it. A <see cref="Classify"/>
        /// call without a noun matches the configured list against it.
        /// </summary>
        public static void RememberRouteNoun(SelectableLevel level, string routeNoun)
        {
            if (level == null)
                return;

            string key = Normalized(routeNoun);
            if (key.Length == 0)
                RouteNounKeys.Remove(level.levelID);
            else
                RouteNounKeys[level.levelID] = key;
        }

        /// <summary>
        /// Every reason <paramref name="level"/> is special, or <see cref="SpecialMoonReason.None"/>
        /// when it is not or when the list excludes it. The planet name is matched with its
        /// all-digit planet-number prefix dropped; the catalogue's display name also drops a
        /// hyphenated catalogue number such as <c>84-2</c>, which this rule does not. A null or empty
        /// <paramref name="routeNoun"/> falls back to the noun remembered for the level.
        /// </summary>
        public static SpecialMoonReason Classify(SelectableLevel level, string routeNoun)
        {
            if (level == null)
                return SpecialMoonReason.None;

            string planetKey = string.Empty;
            string nounKey = string.Empty;
            if (_included.Count > 0 || _excluded.Count > 0)
            {
                planetKey = Normalized(level.PlanetName);
                nounKey = Normalized(routeNoun);
                if (nounKey.Length == 0 && !RouteNounKeys.TryGetValue(level.levelID, out nounKey))
                    nounKey = string.Empty;
            }

            if (IsListed(_excluded, planetKey, nounKey))
                return SpecialMoonReason.None;

            SpecialMoonReason reasons = LevelDataReasons(level);
            if (HasDropOffDesk(level))
                reasons |= SpecialMoonReason.DropOffDesk;
            if (IsListed(_included, planetKey, nounKey))
                reasons |= SpecialMoonReason.Configured;
            return reasons;
        }

        private static SpecialMoonReason LevelDataReasons(SelectableLevel level)
        {
            SpecialMoonReason reasons = SpecialMoonReason.None;
            if (!level.spawnEnemiesAndScrap)
                reasons |= SpecialMoonReason.NonSpawning;
            if (HasNoInterior(level.dungeonFlowTypes))
                reasons |= SpecialMoonReason.NoInterior;
            return reasons;
        }

        /// <summary>Test seam: replaces the drop-off desk probe (null restores the scene search) and forgets every sighting.</summary>
        internal static void SetDropOffDeskProbeForTests(Func<bool> probe)
        {
            _deskProbe = probe ?? ProbeDropOffDesk;
            DeskLevelIds.Clear();
            _deskSession = null;
            _probedLevelId = -1;
            _probedDay = -1;
        }

        // Vanilla rolls the interior from these weights. Null or empty falls back to the default
        // flow, so only a non-empty list without one positive weight leaves nothing to generate.
        private static bool HasNoInterior(IntWithRarity[] flows)
        {
            if (flows == null || flows.Length == 0)
                return false;

            for (int i = 0; i < flows.Length; i++)
            {
                if (flows[i] != null && flows[i].rarity > 0)
                    return false;
            }

            return true;
        }

        private static bool HasDropOffDesk(SelectableLevel level)
        {
            StartOfRound start = StartOfRound.Instance;
            if (start == null)
                return DeskLevelIds.Contains(level.levelID);

            if (!ReferenceEquals(start, _deskSession))
            {
                _deskSession = start;
                DeskLevelIds.Clear();
                _probedLevelId = -1;
                _probedDay = -1;
            }

            if (start.shipHasLanded && start.currentLevel == level)
            {
                int day = start.gameStats != null ? start.gameStats.daysSpent : 0;
                if (_probedLevelId != level.levelID || _probedDay != day)
                {
                    _probedLevelId = level.levelID;
                    _probedDay = day;
                    if (_deskProbe())
                        DeskLevelIds.Add(level.levelID);
                }
            }

            return DeskLevelIds.Contains(level.levelID);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ProbeDropOffDesk() => UnityEngine.Object.FindObjectOfType<DepositItemsDesk>() != null;

        // Both keys are already normalized; an empty key matches nothing.
        private static bool IsListed(HashSet<string> names, string planetKey, string nounKey)
        {
            if (names.Count == 0)
                return false;

            return (planetKey.Length > 0 && names.Contains(planetKey))
                || (nounKey.Length > 0 && names.Contains(nounKey));
        }

        private static string Normalized(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return string.Empty;

            if (NormalizedNames.TryGetValue(raw, out string key))
                return key;

            if (NormalizedNames.Count >= NormalizedNameCacheLimit)
                NormalizedNames.Clear();
            key = NormalizeName(raw);
            NormalizedNames.Add(raw, key);
            return key;
        }

        // The identity Ship Systems' MoonCatalogueGrouping gives this list (NormalizeSpecialConfigName):
        // trim, drop a planet number followed by whitespace ("71 Gordion" is Gordion), then keep only
        // letters, digits and '/', lower-cased. Both sides of a match go through it.
        private static string NormalizeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            name = name.Trim();
            int prefixEnd = 0;
            while (prefixEnd < name.Length && char.IsDigit(name[prefixEnd]))
                prefixEnd++;
            if (prefixEnd > 0 && prefixEnd < name.Length && char.IsWhiteSpace(name[prefixEnd]))
                name = name.Substring(prefixEnd).TrimStart();

            var key = new StringBuilder(name.Length);
            foreach (char character in name.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(character) || character == '/')
                    key.Append(character);
            }

            return key.ToString();
        }
    }
}
