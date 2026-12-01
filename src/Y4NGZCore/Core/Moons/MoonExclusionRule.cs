using System;
using Y4NGZCompany.Core;

namespace Y4NGZCore.Moons
{
    /// <summary>
    /// The moons a contract or an escalation never lands on: a planet name containing Gordion,
    /// Company, Shutter or Liquidation, and in one mode every moon <see cref="SpecialMoonRule"/>
    /// calls special. The name test reads the level alone, so every peer agrees on it; the special
    /// mode carries that rule's per-machine parts (desk sightings, the configured list).
    /// </summary>
    internal static class MoonExclusionRule
    {
        /// <summary>
        /// True when <paramref name="level"/>'s <c>PlanetName</c> contains one of the excluded names
        /// (ordinal, ignoring case, untrimmed), or, with <paramref name="includeSpecialMoons"/>, when
        /// <see cref="SpecialMoonRule.IsSpecial(SelectableLevel)"/> is true for it; that rule is asked
        /// first. False for null.
        /// </summary>
        internal static bool IsExcluded(SelectableLevel level, bool includeSpecialMoons)
        {
            if (level == null)
                return false;

            if (includeSpecialMoons && SpecialMoonRule.IsSpecial(level))
                return true;

            string name = level.PlanetName ?? string.Empty;
            return name.IndexOf("Gordion", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Company", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Shutter", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Liquidation", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
