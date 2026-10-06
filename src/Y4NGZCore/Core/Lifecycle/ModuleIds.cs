using System;

namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// One protocol identity per shipped plugin, plus the name a player sees for it.
    ///
    /// <para><b>Why this is not in <c>Modules/</c> with the handshake that uses it
    /// (#613 task 2.2).</b> The <c>Y4NGZCore.Modules</c> contract layer is required to be feature
    /// neutral — <c>ModuleContractsRegression.CheckContractLayerIsFeatureNeutral</c> refuses any
    /// file there that names a feature in code, because a seam that names one of the features it
    /// decouples has stopped decoupling them. A table of "which plugins exist and what are they
    /// called" is the exact opposite of neutral, and it is the same kind of table
    /// <see cref="ModuleHarmonyIds"/> already is. So it lives here, beside that one, and
    /// <c>Modules/Net/</c> stays a set of files that know nothing about any feature: the manifest
    /// carries opaque id strings and the evaluator compares them.</para>
    ///
    /// <para><b>Deliberately not the BepInEx GUIDs.</b> Those are Harmony owner identities and
    /// change meaning if a plugin is re-GUIDed; these are wire identities and must survive that.
    /// They are also short, because every one of them can end up inside a disconnect reason a
    /// player reads on the main menu.</para>
    ///
    /// <para><b>Frozen.</b> An id that changes makes every installed build report the new one as a
    /// module the peer does not have. Add ids; do not rename them.</para>
    /// </summary>
    public static class ModuleIds
    {
        /// <summary>Contracted — contracts, escalations, quota progression.</summary>
        public const string Contracted = "contracted";

        /// <summary>Ship Systems — fuel and ship power/battery (post-#666 scope).</summary>
        public const string ShipSystems = "shipsystems";

        /// <summary>
        /// Y4NGZTerminalUpgrades (#666) — custom terminal, store and purchase networking,
        /// ship layout/refits/upgrades and requisition votes, monitor row. Its wire surface
        /// is the eight <c>LGUShipSystems.*</c> vote/upgrade/refit named messages that moved
        /// out of Ship Systems plus the two <c>Y4NGZCompany.StorePurchase*</c> names.
        /// </summary>
        public const string TerminalUpgrades = "terminalupgrades";

        /// <summary>LethalCCTV — cameras, security, mainframe, stashes, ship turret.</summary>
        public const string Cctv = "cctv";

        /// <summary>
        /// Monitor Takeover — the quota milestone registry and its rewards, milestone unlock
        /// gating, the quota announcement, the takeover presentation and Mask Man, and the final
        /// quota ending with its forced route (#614 task 3.1).
        ///
        /// <para>Its wire surface is entirely <c>CustomMessagingManager</c> named messages —
        /// <c>EndingManager</c>'s five, <c>QuotaUnlockAnnouncement</c>'s one,
        /// <c>QuotaTakeoverDebugController</c>'s one and <c>QuotaProgressionRegistry</c>'s — with
        /// no woven RPC anywhere, so a revision bump is about those payloads and nothing else.</para>
        /// </summary>
        public const string MonitorTakeover = "monitortakeover";

        /// <summary>
        /// The name to show a player for <paramref name="moduleId"/>. An id this build has never
        /// heard of comes back unchanged rather than as "unknown": a newer peer advertising a
        /// module this build predates should name it, not hide it.
        /// </summary>
        public static string DisplayName(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId))
                return "A Y4NGZ module";

            switch (moduleId.Trim().ToLowerInvariant())
            {
                case ShipSystems:
                    return "Y4NGZ Ship Systems";
                case TerminalUpgrades:
                    return "Y4NGZ Terminal + Upgrades";
                case Contracted:
                    return "Y4NGZ Contracted";
                case Cctv:
                    return "LethalCCTV";
                case MonitorTakeover:
                    return "Y4NGZ Monitor Takeover";
                default:
                    return moduleId.Trim();
            }
        }
    }
}
