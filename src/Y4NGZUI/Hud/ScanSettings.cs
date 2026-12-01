using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (K1): owns the persisted <c>[Scan] Sweep Reveal</c> and <c>[Scan] Show Distance</c> keys, both default true.
    /// Sweep Reveal: an accepted ping sweeps a ring out from the crosshair, the Scan prefab's tags appear as it
    /// passes them (nearest first) and the Total counts them up with a quota bar; off, tags appear at once and the
    /// Total reads vanilla's text with no bar. Show Distance: each tag reads its distance; off, today's subtext.
    /// Read per frame, so a save applies at once. Only the Scan prefab (Hairline) reads them.
    /// <para>#1523 (K2): also <c>[Scan] Threat Tags</c> and <c>[Scan] Pin On Hold</c>, both default true. Threat Tags:
    /// creature tags get corner brackets and a pulse and read <c>UNKNOWN ENTITY</c> until the creature is in the
    /// bestiary; off, a plain tag with vanilla's header. Pin On Hold: holding the scan key after a ping pins the most
    /// valuable visible scrap; off, nothing is pinned and hold-to-pin's pins are released.</para>
    /// </summary>
    internal static class ScanSettings
    {
        internal const string ConfigSection = "Scan";

        internal static ConfigEntry<bool> SweepReveal { get; private set; }

        internal static ConfigEntry<bool> ShowDistance { get; private set; }

        /// <summary>The sweep reveal is on; false while unbound.</summary>
        internal static bool SweepRevealEnabled => SweepReveal != null && SweepReveal.Value;

        /// <summary>Tags show their distance; false while unbound.</summary>
        internal static bool ShowDistanceEnabled => ShowDistance != null && ShowDistance.Value;

        internal static ConfigEntry<bool> ThreatTags { get; private set; }

        internal static ConfigEntry<bool> PinOnHold { get; private set; }

        /// <summary>#1523 (K2): enemy tags draw threat brackets, pulse and hide unknown names; false while unbound.</summary>
        internal static bool ThreatTagsEnabled => ThreatTags != null && ThreatTags.Value;

        /// <summary>#1523 (K2): holding the scan key pins the most valuable visible scrap; false while unbound.</summary>
        internal static bool PinOnHoldEnabled => PinOnHold != null && PinOnHold.Value;

        internal static void BindConfig(ConfigFile config)
        {
            if (SweepReveal != null || config == null)
                return;

            SweepReveal = config.Bind(ConfigSection, "Sweep Reveal", true,
                "Hairline theme only. A scan sweeps a ring out from the crosshair and reveals tags nearest first while the total counts up against the quota. Off shows every tag at once with the game's total and no quota bar.");
            ShowDistance = config.Bind(ConfigSection, "Show Distance", true,
                "Hairline theme only. Each scan tag shows its distance in meters. Off shows the game's scan text only.");
            // #1523 (K2): bound with K1's keys, inside the same process-once guard.
            ThreatTags = config.Bind(ConfigSection, "Threat Tags", true,
                "Hairline theme only. Scan tags on creatures get red corner brackets and a pulse, and read UNKNOWN ENTITY until the creature is in the bestiary.");
            PinOnHold = config.Bind(ConfigSection, "Pin On Hold", true,
                "Hairline theme only. Holding the scan key pins the most valuable visible item for 20 s, with an arrow on the screen edge while it is off screen.");
        }
    }
}
