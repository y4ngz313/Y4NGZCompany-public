using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Lifecycle;

namespace Y4NGZCompany.TerminalUpgrades
{
    /// <summary>
    /// The Terminal + Upgrades plugin (#666): the custom terminal (moons/constellations,
    /// fuel, upgrades screens and the terminal session), the store and its purchase
    /// networking, ship layout/refits/upgrades with the requisition vote, and the monitor
    /// row. Split out of Y4NGZShipSystems, which keeps fuel and ship power/battery.
    ///
    /// <para><b>Namespace, not assembly.</b> Everything this assembly vends keeps the
    /// <c>Y4NGZCompany.*</c> namespaces it has always had — companion mods resolve those by
    /// string and the plan freezes them. Only the assembly changed.</para>
    ///
    /// <para><b>No netcode weave.</b> This assembly declares no NetworkBehaviour and no
    /// [ServerRpc]/[ClientRpc]; its whole wire surface is CustomMessagingManager named
    /// messages — the eight <c>LGUShipSystems.*</c> vote/upgrade/refit names and the two
    /// <c>Y4NGZCompany.StorePurchase*</c> names — so there is no
    /// <c>NetcodeRuntimeBootstrap.Initialize</c> call here: with nothing woven, its
    /// requireInitializers guard would take the plugin down at Awake.</para>
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    // Hard: this assembly compiles against Y4NGZCore (the module contract layer, the monitor
    // arbiter, the shared facility layer) and must load after it.
    [BepInDependency("com.y4ngz.core", "1.0.10")]
    // Hard: the custom terminal presentation is built on InteractiveTerminalAPI, and DawnLib
    // is a compile-time reference of the moon-catalogue integration.
    [BepInDependency("WhiteSpike.InteractiveTerminalAPI", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("com.github.teamxiaolan.dawnlib", BepInDependency.DependencyFlags.HardDependency)]
    // NO dependency on com.y4ngz.company or com.y4ngz.company.shipsystems is declared here,
    // and none may be added — the #613 cycle postmortem on ShipSystemsPlugin applies to this
    // plugin unchanged: our own GUIDs must never form an edge cycle, and the split
    // assemblies talk only through Y4NGZCore contracts.
    [BepInDependency("imabatby.lethallevelloader", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("darmuh.TerminalStuff", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.github.darmuh.LethalConstellations", BepInDependency.DependencyFlags.SoftDependency)]
    // Soft: Wider Ship Mod and 2 Story Ship own the layout bundles this feature borrows, and
    // CustomPosters snapshots installed ship mods. These attributes moved here from
    // ShipSystemsPlugin with ShipLayoutModIntegration (#666) — they exist so it can find
    // those bundles and strip their auto-apply patches, and that code is here now.
    [BepInDependency(ShipSystems.Layout.ShipLayoutModIntegration.WiderShipModGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ShipSystems.Layout.ShipLayoutModIntegration.TwoStoryShipModGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ShipSystems.Layout.ShipLayoutModIntegration.CustomPostersModGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class TerminalUpgradesPlugin : BaseUnityPlugin
    {
        /// <summary>
        /// This plugin's BepInEx GUID, which is also the Harmony owner id every patch here
        /// is applied under. Aliased to the Core table; the literal is frozen.
        /// </summary>
        public const string Guid = ModuleHarmonyIds.TerminalUpgrades;

        /// <summary>
        /// Plugin display name. NOT the config file's name: BepInEx 5 names
        /// <c>BaseUnityPlugin.Config</c> after the plugin GUID, so this plugin's file is
        /// <c>com.y4ngz.company.terminalupgrades.cfg</c>.
        /// </summary>
        public const string Name = "Y4NGZTerminalUpgrades";

        /// <summary>Plugin version.</summary>
        public const string Version = "1.0.0";

        /// <summary>
        /// The wire-protocol revision this build speaks, advertised through
        /// <see cref="Y4NGZCore.Modules.Net.ModuleHandshakeService"/>.
        ///
        /// <para><b>What it covers:</b> the eight frozen <c>LGUShipSystems.*</c>
        /// vote/upgrade/refit named messages and their payload layouts, and the two
        /// <c>Y4NGZCompany.StorePurchase*</c> names and theirs — exactly the halves that
        /// left Ship Systems' revision-1 manifest in #666.</para>
        ///
        /// <para><b>When to bump it:</b> only when one of those payloads, or the
        /// host-authoritative meaning of one, changes such that a peer on the previous
        /// revision would misread it. Not for a <see cref="Version"/> change.</para>
        /// </summary>
        public const int TerminalUpgradesProtocolRevision = 1;

        /// <summary>The Harmony owner id, by its historical alias shape.</summary>
        internal const string HarmonyId = Guid;

        /// <summary>
        /// Name of the GameObject that owns <see cref="TerminalUpgradesHost"/>. Every
        /// per-frame tick and every teardown this plugin performs hangs off that object's
        /// lifetime.
        /// </summary>
        internal const string HostObjectName = "Y4NGZTerminalUpgrades_Host";

        internal static TerminalUpgradesPlugin Instance { get; private set; }

        /// <summary>
        /// The MonoBehaviour anything in this assembly should run a coroutine on. Never the
        /// plugin component itself: that lives on BepInEx's shared, externally destroyable
        /// manager object, while this is our own. Same reasoning as ShipSystemsPlugin's.
        /// </summary>
        internal static MonoBehaviour CoroutineHost { get; private set; }

        private Harmony _harmony;
        private TerminalUpgradesHost _host;
        private bool _applicationQuitting;

        private void Awake()
        {
            Instance = this;

            // Bind only this plugin's own two channels; the fuel/power plugin binds
            // ShipSystems, Contracted binds its own three, Monitor Takeover its own.
            ModuleLog.Store = Logger;
            ModuleLog.Terminal = Logger;
            ModuleTickRegistry.WarningSink = message => Logger.LogWarning(message);

            SplitAssemblyDiagnostics.Report(Logger);

            // Import before the first Bind so BepInEx resolves migrated values, not defaults.
            TerminalUpgradesConfigMigration.MigrateConfigSafely(Config, Logger);

            // #393: not on BepInEx's shared manager object — a self-owned, hide-flagged host
            // is unreachable by Find-based cleanup, so our lifetime is ours alone.
            var hostObject = new GameObject(HostObjectName)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            UnityEngine.Object.DontDestroyOnLoad(hostObject);
            _host = hostObject.AddComponent<TerminalUpgradesHost>();
            CoroutineHost = _host;

            // The cross-plugin module handshake — published before anything can join, so the
            // first client to connect is compared against a complete manifest.
            Y4NGZCore.Modules.Net.ModuleHandshakeService.Publish(
                ModuleIds.TerminalUpgrades,
                TerminalUpgradesProtocolRevision,
                Version);

            _harmony = new Harmony(Guid);

            Initialize(Config, Logger, _harmony, InitializeModule);

            // Only now that every module is initialized does the host start ticking and
            // become responsible for teardown.
            _host.Activate(_harmony, Logger);

            Logger.LogInfo($"{Name} v{Version} loaded.");
        }

        private void OnApplicationQuit()
        {
            _applicationQuitting = true;
        }

        /// <summary>
        /// Safety net only, mirroring <c>ShipSystemsPlugin.OnDestroy</c>'s three reachable
        /// branches: nothing to do once the host tore down; leave everything applied when a
        /// live activated host survives the shared manager object's destruction; and unwind
        /// a partial Awake when the host was created but never activated.
        /// </summary>
        private void OnDestroy()
        {
            if (TerminalUpgradesHost.HasTornDown)
                return;

            if (_host != null && _host.IsActivated)
            {
                if (_applicationQuitting)
                {
                    Logger.LogDebug(
                        $"[Y4NGZTerminalUpgrades] Plugin component destroyed during application quit; "
                        + $"'{HostObjectName}' is still alive and owns the shutdown.");
                    return;
                }

                Logger.LogWarning(
                    "[Y4NGZTerminalUpgrades] The plugin component's GameObject was destroyed mid-session "
                    + $"(frame={Time.frameCount}). '{HostObjectName}' is alive, so nothing was torn down: "
                    + "the tick registrations and every Harmony patch this plugin applied remain ACTIVE "
                    + "and gameplay continues normally.");
                return;
            }

            TerminalUpgradesHost.TearDown(_harmony, Logger);
        }

        /// <summary>
        /// Initialise the command systems, Terminal and the Store, in that order — the same
        /// order and isolation the pre-split ShipSystemsPlugin used for its three modules.
        /// </summary>
        internal static void Initialize(
            BepInEx.Configuration.ConfigFile config,
            ManualLogSource logger,
            Harmony harmony,
            Action<string, Action> isolate)
        {
            isolate("Terminal Upgrades", () => Bootstrap.TerminalUpgradesBootstrap.Initialize(config, logger, harmony));
            isolate("Terminal", () => Bootstrap.TerminalBootstrap.Initialize(config, logger, harmony));
            isolate("Shop", () => Bootstrap.StoreBootstrap.Initialize(
                config,
                logger,
                harmony,
                terminalOwned: Bootstrap.TerminalBootstrap.CustomPresentationEnabled));

            // Shutdown subscribers, in the slots the pre-split ordered block gave them.
            // Registered here rather than from the bootstraps so they are registered whether
            // or not a bootstrap returned early on a disabled config toggle.
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.TerminalUpgrades,
                ModuleTeardownOrder.TerminalUpgrades,
                "TerminalUpgradesBootstrap",
                Bootstrap.TerminalUpgradesBootstrap.Shutdown);
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.TerminalUpgrades,
                ModuleTeardownOrder.StorePurchaseNetwork,
                "StorePurchaseNetwork",
                ShipSystems.Store.StorePurchaseNetwork.Unregister);
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.TerminalUpgrades,
                ModuleTeardownOrder.Terminal,
                "TerminalBootstrap",
                Bootstrap.TerminalBootstrap.Shutdown);

            // #453: this plugin's one known writer of the local player's interact-gating
            // flags — the refit's player restore. Moved here from ShipSystemsPlugin with the
            // refit code. The method name is a literal because RestorePlayersAfterRefit is
            // private; the typeof still makes a rename of the *type* a compile error.
            InputWatchdogWriterRegistry.Register(
                typeof(Y4NGZCompany.ShipSystems.Layout.ShipCommandController),
                "Terminal Upgrades",
                "RestorePlayersAfterRefit");
        }

        /// <summary>
        /// Per-module isolation, identical in shape to the sibling plugins'. A module that
        /// throws during init must not stop the other two from initialising.
        /// </summary>
        internal static void InitializeModule(string label, Action initialize)
        {
            try
            {
                initialize();
            }
            catch (Exception ex)
            {
                ModuleLog.Terminal?.LogError(
                    $"Y4NGZTerminalUpgrades module '{label}' failed to initialize: {ex}");
            }
        }
    }

    /// <summary>
    /// Runtime host for the Terminal + Upgrades plugin: owns this plugin's per-frame tick
    /// pump and its teardown. Same shape as <c>ShipSystemsHost</c>, one owner id.
    /// </summary>
    internal sealed class TerminalUpgradesHost : MonoBehaviour
    {
        private static bool _tornDown;

        private Harmony _harmony;
        private ManualLogSource _log;
        private bool _activated;
        private bool _applicationQuitting;

        /// <summary>True once this plugin's shutdown sequence has run, from either owner.</summary>
        internal static bool HasTornDown => _tornDown;

        /// <summary>True once <see cref="Activate"/> has run.</summary>
        internal bool IsActivated => _activated;

        internal void Activate(Harmony harmony, ManualLogSource log)
        {
            _harmony = harmony;
            _log = log;
            _activated = true;
        }

        /// <summary>
        /// Pumps <see cref="ModuleTickRegistry"/>. Frame-scoped like every sibling host:
        /// whichever host's LateUpdate Unity reaches first that frame does the work, and
        /// every host must pump because any other plugin can be the one not installed.
        /// </summary>
        private void LateUpdate()
        {
            if (!_activated)
                return;

            ModuleTickRegistry.Tick(Time.frameCount);
        }

        private void OnApplicationQuit()
        {
            _applicationQuitting = true;
        }

        private void OnDestroy()
        {
            if (!_activated)
                return;

            if (!_applicationQuitting)
            {
                _log?.LogError(
                    "[Y4NGZTerminalUpgrades] Host destroyed outside application shutdown " +
                    $"(frame={Time.frameCount}). The terminal, the store network pump, the " +
                    "upgrade/vote systems and every Harmony patch this plugin applied are " +
                    "going down with it.");
            }

            TearDown(_harmony, _log);
        }

        /// <summary>
        /// Idempotent: the first caller (host or the plugin's safety-net OnDestroy) wins.
        /// One Harmony owner, one <c>UnpatchSelf</c> — unpatching another plugin's id from
        /// here is the exact failure the split's separate ids exist to make impossible.
        /// </summary>
        internal static void TearDown(Harmony harmony, ManualLogSource log)
        {
            if (_tornDown)
                return;
            _tornDown = true;

            ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.TerminalUpgrades);

            if (harmony == null)
                return;

            try
            {
                harmony.UnpatchSelf();
            }
            catch (Exception ex)
            {
                log?.LogWarning(
                    "Y4NGZTerminalUpgrades shutdown warning: UnpatchSelf failed for Harmony id "
                    + $"'{harmony.Id}': {ex.Message}");
            }
        }
    }
}
