using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace Y4NGZCore
{
    /// <summary>
    /// Shared runtime services for the Y4NGZ plugin family. Loads before every
    /// plugin that declares a hard dependency on <see cref="PluginGuid"/>.
    ///
    /// #393: Awake-only by design — no Update/LateUpdate, no OnDestroy, so nothing here depends
    /// on BepInEx's shared manager object surviving. If per-frame work or teardown is ever added,
    /// add a self-owned HideAndDontSave + DontDestroyOnLoad host object first (see
    /// <c>LethalCCTV_Host</c> / <c>Y4NGZCompany_Host</c>).
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    // Soft: BepInEx loads DawnLib before Core when it is installed; Core still loads without it.
    [BepInDependency("com.github.teamxiaolan.dawnlib", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class CorePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.y4ngz.core";
        public const string PluginName = "Y4NGZCore";
        public const string PluginVersion = "1.0.18";

        public static CorePlugin Instance { get; private set; }

        public static ManualLogSource Log { get; private set; }

        private static Modules.Quota.QuotaCreditsRewardProvider _creditsRewardProvider;

        private static readonly Dictionary<string, Action<string>> OwnerWarningSinks =
            new Dictionary<string, Action<string>>(StringComparer.Ordinal);

        // The optional mods Core's bridges look up, by BepInEx GUID, for Core's load receipt, beyond
        // its soft dependencies, which the receipt lists first.
        private static readonly string[] ReceiptBridgedGuids =
        {
            "com.y4ngz.company.lethalcctv", // LethalCctvCompat, InteriorPlacementReviewHints
            Y4NGZCompany.Core.Compat.GeneralImprovementsMonitors.PluginGuid,
            "com.y4ngz.debugtools", // MobIgnoreBridge
            Y4NGZCompany.Core.Compat.FacilityMeltdownCompat.PLUGIN_GUID,
            "com.y4ngz.interactions", // InteractionsBridge
            Y4NGZCompany.Core.Compat.Y4NGZUpgradesCompat.PLUGIN_GUID,
            Compat.Type05SpawnListGuard.PluginGuid, // Type05SpawnListGuard
        };

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            // First, so a later failure in this Awake still leaves the older-package check and every
            // plugin's receipt, which print at the first scene load after all plugins' Awake.
            Diagnostics.LoadReceipt.InstallHook();
            Diagnostics.LoadReceipt.Register(this, Log, "Y4NGZCore.Receipt", ReceiptBundles, ReceiptBridgedGuids);
            // Deferred to the first scene load so optional Y4NGZType05 has finished chainloading first.
            Compat.Type05SpawnListGuard.InstallHook();
            // The neutral module-contract layer under Y4NGZCore.Modules is plain BCL so the
            // off-engine regression harnesses can execute it, so it cannot reach BepInEx by
            // itself. Point its warning sink at this plugin's logger; with no sink installed
            // its warnings are dropped, which is correct off-engine and wrong in a profile.
            Modules.ModuleDiagnostics.WarningSink = message => Log.LogWarning(message);
            Lifecycle.ModuleTickRegistry.SinkForOwner = WarningSinkFor;
            // Defer plugin discovery until HUD ownership resolves, after plugin Awake has finished.
            Y4NGZCompany.Experience.UITheme.HudSurfaceOwnership.PluginLoadedProbe = ownerId =>
            {
                foreach (string pluginId in BepInEx.Bootstrap.Chainloader.PluginInfos.Keys)
                {
                    if (string.Equals(pluginId, ownerId, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            };
            // Shop-item registration and day rollover must remain safe without
            // the optional custom terminal. Both consumers already depend on Core.
            Y4NGZCompany.ShipSystems.ShipTerminal.TerminalSalesCapacity.Initialize();
            // The surface arbiter has to hear about ship refits, or an owner that held a
            // monitor surface across one silently stops being on screen. Subscribing here means
            // it is listening before any layout owner can publish, and in a profile with no
            // layout owner the subscription simply never fires.
            Modules.Monitor.MonitorArbiter.SubscribeToShipLayout();
            Modules.Monitor.MonitorArbiter.SubscribeToRoundEvents();
            // Round and session boundaries any plugin can subscribe to instead of patching vanilla.
            // The log gate re-arms first in each event, so the event's other subscribers already
            // log into the new round.
            Lifecycle.RoundEventPatches.Install();
            Lifecycle.RoundEvents.Subscribe(Lifecycle.RoundEvent.ShipReadyToLand, Lifecycle.ModuleHarmonyIds.Core,
                int.MinValue, "LogGate.ClearRound", Diagnostics.LogGate.ClearRound);
            Lifecycle.RoundEvents.Subscribe(Lifecycle.RoundEvent.Disconnected, Lifecycle.ModuleHarmonyIds.Core,
                int.MinValue, "LogGate.ClearRound", Diagnostics.LogGate.ClearRound);
            // The presentation scopes (external/primary takeover, quota presentation)
            // are Core state now that their two consumers live in different plugins; the thin
            // capability sinks over them register here so a takeover coordinates whichever
            // subset of the split ship plugins is installed.
            Modules.ShipSystems.ShipPresentationScopes.RegisterCapabilities();
            // Scan-node pins keep a plugin's chosen nodes on the local scan HUD through vanilla's
            // own assignment, so every scan renderer draws them; installed here so any plugin can pin.
            Y4NGZCompany.Experience.Scan.PinnedScanNodes.Install();
            // Creature scan nodes get their tags first when more nodes are in view than the HUD has scan
            // elements, ahead of the pins' postfix; installed here so every plugin's scan benefits.
            Y4NGZCompany.Experience.Scan.ScanCreaturesFirst.Install();
            // The round-end XP entry's rank detail every round-end source reads, captured from vanilla's
            // level-up beside what a provider publishes; installed here so any round-end owner sees it.
            Y4NGZCompany.Experience.UITheme.HudRoundEndRankPatches.Install();
            // Core pays the credits reward kind itself, into the host's terminal purse, so
            // any offering feature reaches it through the reward broker. Registered for the
            // process lifetime and the instance kept, never unregistered: this plugin has no
            // teardown by design. Its paid-action set is scoped by the purse's session key
            // (new host session, ResetShip), not by this registration.
            if (_creditsRewardProvider == null)
            {
                Runtime.Quota.TerminalCreditPurse.InstallRunResetHook();
                _creditsRewardProvider = new Modules.Quota.QuotaCreditsRewardProvider(
                    Runtime.Quota.TerminalCreditPurse.Shared);
                Modules.Quota.QuotaRewardBroker.RegisterProvider(_creditsRewardProvider);
                // Item payouts stay owed until a landing; Core owns their provider and value sync.
                Modules.Quota.NextLandingItemSpawner.Install();
                Modules.Quota.QuotaRewardBroker.RegisterProvider(new Modules.Quota.NextLandingItemRewardProvider(
                    Modules.Quota.NextLandingItemSpawner.IsHost,
                    Modules.Quota.NextLandingItemSpawner.IsShipLanded,
                    Modules.Quota.NextLandingItemSpawner.ItemExists,
                    Modules.Quota.NextLandingItemSpawner.SpawnInShip,
                    Modules.Quota.NextLandingItemSpawner.SessionGeneration,
                    message => Log.LogWarning(message)));
            }
            Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
            ReportUnitySerializationHealth();
        }

        private static IEnumerable<KeyValuePair<string, Diagnostics.BundleState>> ReceiptBundles()
        {
            yield return new KeyValuePair<string, Diagnostics.BundleState>(
                Y4NGZCompany.ShipSystems.Rendering.Outlines.OutlineRuntimeAssets.BundleName,
                OutlineReceiptState());
        }

        private static Diagnostics.BundleState OutlineReceiptState()
        {
            if (Y4NGZCompany.ShipSystems.Rendering.Outlines.OutlineRuntimeAssets.ReceiptLoaded)
                return Diagnostics.BundleState.Loaded;
            if (!Y4NGZCompany.ShipSystems.Rendering.Outlines.OutlineRuntimeAssets.ReceiptFilePresent())
                return Diagnostics.BundleState.Missing;
            return Y4NGZCompany.ShipSystems.Rendering.Outlines.OutlineRuntimeAssets.ReceiptLoadAttempted
                ? Diagnostics.BundleState.Failed
                : Diagnostics.BundleState.Later;
        }

        /// <summary>
        /// The sink for one owner's tick-registry and round-event warnings: a log source named
        /// after the owning plugin, so the line shows which plugin's subscriber failed, or Core's
        /// own log when the owner is not a loaded plugin. Resolved at the owner's first warning,
        /// so a plugin that loads after Core is found, and kept once found.
        /// </summary>
        private static Action<string> WarningSinkFor(string owner)
        {
            if (owner != null && OwnerWarningSinks.TryGetValue(owner, out Action<string> sink))
                return sink;

            if (owner == null || owner == PluginGuid
                || !BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(owner, out var info)
                || info?.Metadata == null)
                return message => Log.LogWarning(message);

            ManualLogSource source = BepInEx.Logging.Logger.CreateLogSource(info.Metadata.Name);
            sink = message => source.LogWarning(message);
            OwnerWarningSinks[owner] = sink;
            return sink;
        }

        /// <summary>
        /// #591 — one-shot boot canary for Unity's JsonUtility.
        ///
        /// JsonUtility only serializes fields the runtime believes are
        /// serializable, and for plugin-declared types that belief is installed
        /// by the FixPluginTypesSerialization preloader patcher. When the patcher
        /// does not run, JsonUtility does not throw and does not warn: it writes
        /// <c>{}</c> and reads back a default instance. That failure was diagnosed
        /// once, expensively, from a shipped profile whose review pack loaded zero
        /// records.
        ///
        /// Y4NGZ's own stores no longer depend on it (see
        /// <c>Y4NGZCompany.Core.Y4NGZJson</c>), but other mods in the profile
        /// still do, so the diagnosis is worth logging where anyone reading the
        /// log will find it. Fires at most once per process.
        /// </summary>
        private static void ReportUnitySerializationHealth()
        {
            if (_serializationCanaryReported)
                return;
            _serializationCanaryReported = true;

            string failure;
            try
            {
                SerializationCanary probe = new SerializationCanary { canaryValue = 4711 };
                string json = JsonUtility.ToJson(probe);
                SerializationCanary roundTripped = JsonUtility.FromJson<SerializationCanary>(json);

                if (!string.IsNullOrEmpty(json) &&
                    json.IndexOf("canaryValue", StringComparison.Ordinal) >= 0 &&
                    roundTripped != null &&
                    roundTripped.canaryValue == 4711)
                    return;

                failure = $"round-trip returned '{json}'";
            }
            catch (Exception ex)
            {
                failure = $"round-trip threw {ex.GetType().Name}: {ex.Message}";
            }

            Log.LogError(
                "Unity JsonUtility is not serializing plugin-declared types in this profile " +
                $"({failure}). The likely broken component is the FixPluginTypesSerialization " +
                "preloader patcher (missing, failed to run, or an incompatible version) — check " +
                "BepInEx/patchers and the preloader log. Y4NGZ plugins read and write their own " +
                "local data without JsonUtility, so they are unaffected, but ANY other mod in " +
                "this profile that saves or loads through JsonUtility will silently lose its " +
                "data with no error of its own.");
        }

        private static bool _serializationCanaryReported;

        /// <summary>
        /// Deliberately declared here, in plugin code, rather than reusing a Unity
        /// type: a Unity built-in would serialize either way and prove nothing.
        /// </summary>
        [Serializable]
        private sealed class SerializationCanary
        {
            public int canaryValue;
        }
    }
}
