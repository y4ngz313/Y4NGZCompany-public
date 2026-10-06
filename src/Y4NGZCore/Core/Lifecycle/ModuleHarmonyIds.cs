using System;

namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// One Harmony owner id per future assembly.
    ///
    /// <para><b>Why these are constants in Core and not each bootstrap's own literal
    /// (#612 task 1.4).</b> Before this type all five bootstrap Harmony aliases resolved to
    /// the single id <c>com.y4ngz.company</c> — <c>ContractsBootstrap.PLUGIN_GUID</c>,
    /// <c>ShipSystemsBootstrap.PluginGuid</c>, <c>TakeoverBootstrap.PLUGIN_GUID</c> and
    /// <c>TerminalBootstrap</c>'s alias were all <c>= Y4NGZCompany.Plugin.Guid</c>, and
    /// <c>Plugin.Awake</c> built exactly one <see cref="HarmonyLib.Harmony"/> from it and
    /// handed the same instance to every bootstrap. Three DLLs sharing one owner id means
    /// <c>UnpatchSelf()</c> in any one of them strips the other two's patches, silently,
    /// at whatever moment that DLL's host object dies. Splitting the id is therefore a
    /// correctness requirement of the split, not a naming preference.</para>
    ///
    /// <para><b>They live in Core</b> because the split's own wiring needs to name all three
    /// from one place while the build is still monolithic — <c>Plugin.Awake</c> constructs
    /// all three instances today — and because a feature must never have to reference
    /// another feature's plugin type just to learn its Harmony id.</para>
    ///
    /// <para><b>Stability.</b> These strings are the BepInEx plugin GUIDs of the three
    /// shipped plugins. Changing one after release orphans the patches of an installed
    /// build mid-session; treat them as frozen.</para>
    /// </summary>
    public static class ModuleHarmonyIds
    {
        /// <summary>
        /// Contracted — contracts, escalations/Bundy, facility support, contract HUD and
        /// reports, contract quota payout. Keeps the historical GUID, so an existing install
        /// keeps its config file and its plugin identity.
        /// </summary>
        public const string Contracted = "com.y4ngz.company";

        /// <summary>
        /// Ship Systems — fuel and ship power/battery (#666). Until the #666 split it also
        /// owned upgrades/refits, the monitor row, the custom terminal and the store; those
        /// now patch under <see cref="TerminalUpgrades"/>.
        /// </summary>
        public const string ShipSystems = "com.y4ngz.company.shipsystems";

        /// <summary>
        /// Y4NGZTerminalUpgrades (#666) — the custom terminal (moons/constellations, fuel,
        /// upgrades screens and the terminal session), the store and its purchase
        /// networking, ship layout/refits/upgrades and the requisition vote, and the
        /// monitor row with its face-claim machinery.
        /// </summary>
        public const string TerminalUpgrades = "com.y4ngz.company.terminalupgrades";

        /// <summary>
        /// Y4NGZCore itself. <b>Not a Harmony owner</b> — Core applies no patches — but it is a
        /// <see cref="ModuleTickRegistry"/> owner, and that registry keys teardown on this same
        /// string namespace.
        ///
        /// <para><b>Why Core needs one (#613 task 2.2).</b>
        /// <see cref="Y4NGZCore.Modules.Net.ModuleHandshakeService"/> pumps from the tick
        /// registry, and the thing it checks is the module set of the <em>whole install</em>. If
        /// it registered under whichever feature plugin happened to publish first, that plugin's
        /// host dying would sweep the handshake out with it (<c>RunTeardown</c> removes an
        /// owner's entries) and every later lobby would silently stop checking. Core has no host
        /// and therefore never tears down, which is exactly the lifetime the handshake wants.</para>
        /// </summary>
        public const string Core = "com.y4ngz.core";

        /// <summary>
        /// Monitor Takeover — monitor takeovers, Mask Man, quota announcement, the final
        /// quota ending and its forced route/survival.
        /// </summary>
        public const string MonitorTakeover = "com.y4ngz.company.monitortakeover";

        /// <summary>
        /// Y4NGZUI (#660) — the centralized UI plugin: theme publisher, gameplay HUD
        /// substrate (visibility gate, HUD host layers, motion facade), the first-party
        /// player HUD, and the vanilla recolor/polish. It is a Harmony owner (the vanilla
        /// theme and settings-menu patches) and a tick-registry owner.
        /// </summary>
        public const string Ui = "com.y4ngz.ui";

        /// <summary>
        /// Bundy's second <c>BepInPlugin</c> GUID, already present in the monolith
        /// (<c>Bootstrap/BundyPluginInfo.cs:5</c>). It belongs to Contracted with the rest of
        /// the escalation and is <em>not</em> a Harmony owner id — Bundy's patches are applied
        /// through <see cref="Contracted"/>. It is named here so the split has one place that
        /// records every GUID this project publishes.
        /// </summary>
        public const string BundyPlugin = "com.y4ngz.company.bundy";

        /// <summary>
        /// True when <paramref name="harmonyId"/> is one of this project's own Harmony owners.
        ///
        /// <para><b>What this is for (#612 task 1.4, D1).</b>
        /// <c>ShipLayoutModIntegration.UnpatchMod</c> strips another mod's auto-apply patches
        /// and needs a self-protection guard so it can never unpatch us. That guard compared
        /// against <c>Y4NGZCompany.Plugin.Guid</c> — one id, back when there was only one. After
        /// the split that method runs inside Ship Systems and the single comparison would guard
        /// Contracted's id only: a caller passing Ship Systems' or Monitor Takeover's id would
        /// sail past it into <c>Harmony.UnpatchID</c> and strip our own patches. Nothing would
        /// throw; the layout would just quietly stop working.</para>
        ///
        /// <para>Checking all three is strictly safer and exactly equivalent in the monolith,
        /// where all three ids are ours and no third-party mod can hold one. The guard's job is
        /// "never unpatch Y4NGZ", and this is that sentence.</para>
        /// </summary>
        public static bool IsY4NGZOwned(string harmonyId)
        {
            if (string.IsNullOrEmpty(harmonyId))
                return false;

            return string.Equals(harmonyId, Contracted, StringComparison.Ordinal)
                || string.Equals(harmonyId, ShipSystems, StringComparison.Ordinal)
                || string.Equals(harmonyId, TerminalUpgrades, StringComparison.Ordinal)
                || string.Equals(harmonyId, MonitorTakeover, StringComparison.Ordinal)
                || string.Equals(harmonyId, Ui, StringComparison.Ordinal)
                || string.Equals(harmonyId, BundyPlugin, StringComparison.Ordinal);
        }
    }
}
