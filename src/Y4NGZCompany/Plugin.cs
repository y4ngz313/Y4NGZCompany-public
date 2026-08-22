using System;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Core;

namespace Y4NGZCompany
{
    [BepInPlugin(Guid, Name, Version)]
    // Hard: Contracted compiles against Y4NGZCore (placement layer, shared keypad,
    // compat shims) and must load after it.
    [BepInDependency("com.y4ngz.core", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("evaisa.lethallib", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("com.github.teamxiaolan.dawnlib", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("WhiteSpike.InteractiveTerminalAPI", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("com.sigurd.csync", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("LethalNetworkAPI", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("com.rune580.LethalCompanyInputUtils", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("Zaggy1024.OpenBodyCams", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("imabatby.lethallevelloader", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("darmuh.TerminalStuff", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.github.darmuh.LethalConstellations", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Zaggy1024.PathfindingLib", BepInDependency.DependencyFlags.SoftDependency)]
    // Soft: the atmosphere plugin owns its own lifecycle since #393 and this mod plays
    // fine without it. The flag only guarantees it chainloads first, so Bundy's
    // escalation music bridge sees it registered on the first perception tick.
    [BepInDependency("com.y4ngz.atmosphere", BepInDependency.DependencyFlags.SoftDependency)]
    // Soft: the blood FX plugin owns its own lifecycle since #393. Bundy's blood goes
    // through BundyBloodFXBridge, which falls back to the legacy particle rigs when this
    // is absent. The flag only guarantees it chainloads first, so the bridge's one-time
    // availability probe sees it registered.
    [BepInDependency("com.y4ngz.bloodfx", BepInDependency.DependencyFlags.SoftDependency)]
    // Soft, not hard: FacilityMeltdown only adds the apparatus-pull security shutdown and
    // the meltdown alarm-light sync, so this mod stays installable without it. The flag
    // also guarantees Meltdown chainloads first, which is what lets FacilityMeltdownCompat
    // resolve MeltdownAPI by name during our own load.
    [BepInDependency("me.loaforc.facilitymeltdown", BepInDependency.DependencyFlags.SoftDependency)]
    // Soft: Wider Ship Mod and 2 Story Ship own the "newship"/"melanieship2story" bundles this
    // mod used to carry copies of. #429 gates those layouts behind Y4NGZCompany's own ship
    // upgrades and borrows the bundle the real mod already loaded, so it stays installable
    // without either. The flags only guarantee both chainload and PatchAll first, which is what
    // lets ShipLayoutModIntegration find their bundle and strip their auto-apply patches.
    [BepInDependency(Y4NGZCompany.ShipSystems.Layout.ShipLayoutModIntegration.WiderShipModGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(Y4NGZCompany.ShipSystems.Layout.ShipLayoutModIntegration.TwoStoryShipModGuid, BepInDependency.DependencyFlags.SoftDependency)]
    // Soft: CustomPosters snapshots installed ship mods, but Y4NGZCompany controls which of
    // those layouts is actually active. Load it first when present so the reflection-only
    // bridge can replace installed-mod presence with active-layout state before poster spawn.
    [BepInDependency(Y4NGZCompany.ShipSystems.Layout.ShipLayoutModIntegration.CustomPostersModGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.y4ngz.company";
        public const string Name = "Y4NGZCompany";
        // 0.2.0: CctvSupportApi.DetectionTimeMultiplierProvider seam for companion mods
        // (per-player camera detection-time scaling, used by Y4NGZUpgrades' Chameleon).
        // 0.3.0: QuotaOverhaulRules.DeathPenaltyFractionModifier seam (Y4NGZUpgrades'
        // Veteran) and CctvSupportApi.TryDisableCamera/IsCameraDisabled per-camera
        // shutdown API (Y4NGZUpgrades' Field Mechanic). Also CctvSupportApi
        // TryBeginLockdown/TryEndLockdown/IsLockdownActive lockdown seam and
        // GetCameraIds/GetCameraLabel camera enumeration (Y4NGZUpgrades'
        // Field Operations tablet).
        public const string Version = "0.3.0";

        internal static Plugin Instance { get; private set; }
        internal static ManualLogSource Log { get; private set; }

        /// <summary>
        /// Name of the GameObject that owns <see cref="Y4NGZCompanyHost"/>. Every per-frame
        /// tick and every teardown this plugin performs hangs off that object's lifetime.
        /// </summary>
        internal const string HostObjectName = "Y4NGZCompany_Host";

        /// <summary>
        /// The MonoBehaviour anything in this assembly should run a coroutine on. Never use the
        /// plugin component itself: it lives on BepInEx's shared, externally destroyable
        /// manager object (see the #393 note in <see cref="Awake"/>), while this is our own.
        /// </summary>
        internal static MonoBehaviour CoroutineHost { get; private set; }

        private Harmony _harmony;
        private Y4NGZCompanyHost _host;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            // #393: do not put runtime components on BepInEx's shared "BepInEx_Manager" object.
            // Verified against BepInEx 5.4.23.5 Chainloader.Start IL: DontDestroyOnLoad on the
            // manager object is unconditional, and Chainloader/HideManagerGameObject gates only
            // the hideFlags = HideAndDontSave store. With the BepInEx default (false) the shared
            // object is therefore findable via GameObject.Find("BepInEx_Manager"), and any mod
            // doing Find-based cleanup can destroy it plus every plugin component on it — which
            // is how LethalCCTV's bootstrap died at frame 0 in one profile. A self-owned,
            // hide-flagged host is unreachable by name, so our lifetime is ours alone.
            var hostObject = new GameObject(HostObjectName)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            UnityEngine.Object.DontDestroyOnLoad(hostObject);
            _host = hostObject.AddComponent<Y4NGZCompanyHost>();
            CoroutineHost = _host;

            NetcodeRuntimeBootstrap.Initialize(Logger, typeof(Plugin).Assembly);

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(Config, Logger);
            Y4NGZCompany.Experience.UITheme.UiTheme.BindConfig(Config);
            QuotaProgressionRegistry.Initialize(Config, Logger);

            _harmony = new Harmony(Guid);

            // #471: relocation mods can return a SandSpider indoors with a null homeNode,
            // making the owning peer throw from every subsequent vanilla AI interval.
            _harmony.PatchAll(typeof(Y4NGZCompany.Core.Compatibility.SandSpiderSearchStateGuardPatch));

            // #453: local input-state watchdog. Bound and patched before any module so a module
            // that strands an interact flag during its own init is already being observed. It is
            // deliberately not inside InitializeModule: it must run whether or not a contract,
            // escalation or ship system is active.
            Y4NGZCompany.Experience.Diagnostics.LocalInputStateWatchdog.Initialize(Config, Logger, _harmony);

            // UITheme vanilla-polish patches (#153): no assembly-wide PatchAll in
            // this plugin, so each embedded patch class registers explicitly.
            _harmony.PatchAll(typeof(QuotaProgressionUnlockPatches));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.VanillaUiThemeHudStartPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.NativePlayerHudStartPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.VanillaUiThemeScanPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.VanillaUiThemeDisplayTipPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.VanillaUiThemePerformanceReportPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.VanillaUiThemeHotbarSlotPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.VanillaUiThemeTerminalStartPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.VanillaUiThemeTerminalLoadNodePatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.TerminalThemeFocusPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.NativeHudColorQuickMenuPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.NativeHudColorMainMenuPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.NativeHudColorSavePatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.NativeHudColorDiscardPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.NativeHudColorResetPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.GameplayUiPauseOpenPatch));
            _harmony.PatchAll(typeof(Y4NGZCompany.Experience.UITheme.GameplayUiPauseClosePatch));
            Y4NGZCompany.Experience.UITheme.GameplayUiVisibility.Initialize();
            Y4NGZCompany.Experience.UITheme.GameplayHudMotion.Initialize();
            Y4NGZCompany.Experience.UITheme.VanillaUiThemePolish.Initialize();
            Y4NGZCompany.Experience.UITheme.TerminalThemeBridge.Initialize();

            // Host object, not the plugin's own: BundyBootstrap AddComponents its debug
            // hotkey behaviour here when DebugLogs is on, and that component must share the
            // hardened lifetime rather than BepInEx's shared object.
            InitializeModule("Bundy", () => Y4NGZCompany.Bootstrap.BundyPlugin.Initialize(Config, Logger, hostObject, _harmony));
            InitializeModule("Contracts", () => Y4NGZCompany.Bootstrap.ContractsBootstrap.Initialize(Config, Logger, _harmony));
            InitializeModule("Ship Systems", () => Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Initialize(Config, Logger, _harmony));
            InitializeModule("Shop", () => Y4NGZCompany.Bootstrap.StoreBootstrap.Initialize(Config, Logger, _harmony, terminalOwned: true));
            InitializeModule("Terminal", () => Y4NGZCompany.Bootstrap.TerminalBootstrap.Initialize(Config, Logger, _harmony));
            InitializeModule("Monitor Takeover", () => Y4NGZCompany.Bootstrap.TakeoverBootstrap.Initialize(Config, Logger, _harmony));

            // Only now that every module is initialized does the host start ticking and
            // become responsible for teardown.
            _host.Activate(_harmony, Logger);

            EffectiveConfigInventory.Write(Config, Logger);

            WarnIfLegacyFoldedModulesLoaded();
            Logger.LogInfo($"{Name} v{Version} loaded.");
        }

        /// <summary>
        /// Safety net only. The real teardown lives on <see cref="Y4NGZCompanyHost"/>; this
        /// runs the same sequence solely for the case where the plugin component itself is
        /// destroyed while the host somehow never was (or never got activated).
        /// </summary>
        private void OnDestroy()
        {
            if (Y4NGZCompanyHost.HasTornDown)
                return;

            Y4NGZCompanyHost.TearDown(_harmony, Logger);
        }

        private static void InitializeModule(string label, Action initialize)
        {
            try
            {
                initialize();
            }
            catch (Exception ex)
            {
                Log.LogError($"Y4NGZCompany module '{label}' failed to initialize: {ex}");
            }
        }

        private static void WarnIfLegacyFoldedModulesLoaded()
        {
            string[] legacyAssemblyNames =
            {
                "LGUContractHUD",
                "LGUShipSystems",
                "LGUTerminal",
                "LGUShop",
                "LGUMonitorTakeover",
                "Bundy"
            };

            string[] loadedLegacy = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetName().Name)
                .Where(name => legacyAssemblyNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (loadedLegacy.Length == 0)
                return;

            Log.LogWarning(
                "Legacy split Y4NGZ module DLL(s) are also loaded and can conflict with Y4NGZCompany: "
                + string.Join(", ", loadedLegacy)
                + ". Remove the old split DLLs from the BepInEx plugin scan tree.");
        }
    }

    /// <summary>
    /// Runtime host for the Contracted plugin: owns the per-frame tick and the teardown that
    /// used to live on <see cref="Plugin"/> itself.
    ///
    /// #393: this rides on the plugin's own <c>Y4NGZCompany_Host</c> GameObject
    /// (<see cref="HideFlags.HideAndDontSave"/> + <c>DontDestroyOnLoad</c>) rather than on
    /// BepInEx's shared manager object, which with the default
    /// <c>Chainloader/HideManagerGameObject=false</c> is discoverable by
    /// <c>GameObject.Find("BepInEx_Manager")</c> and therefore destroyable by any other mod's
    /// cleanup. Losing this component means the ship-systems tick, the quota tick and the
    /// gameplay-UI visibility publish all stop, and <c>Harmony.UnpatchSelf</c> strips every
    /// patch this plugin applied — so an unexpected destroy is logged loudly.
    /// </summary>
    internal sealed class Y4NGZCompanyHost : MonoBehaviour
    {
        private static bool _tornDown;

        private Harmony _harmony;
        private ManualLogSource _log;
        private bool _activated;
        private bool _applicationQuitting;

        /// <summary>True once the shutdown sequence has run, from either owner.</summary>
        internal static bool HasTornDown => _tornDown;

        internal void Activate(Harmony harmony, ManualLogSource log)
        {
            _harmony = harmony;
            _log = log;
            _activated = true;
        }

        private void LateUpdate()
        {
            if (!_activated)
                return;

            QuotaProgressionRegistry.Tick();
            // #420: keeps the host listening for client store orders even when nobody on the host
            // machine ever opens the store UI.
            Y4NGZCompany.ShipSystems.Store.StorePurchaseNetwork.Tick();
            Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Tick();
            Y4NGZCompany.Experience.UITheme.GameplayUiVisibility.PublishCurrentState();
            // #374: forced-critical windows normally expire from the owning Bundy's Update;
            // this host outlives every Bundy instance, so it is the backstop that frees a
            // player whose Bundy died or despawned mid-window.
            Y4NGZCompany.Escalations.Bundy.AI.BundyAIBase.TickForcedCriticalFinisherBackstop();
            // #453: last in the tick so it samples the local player's flags after every system
            // above has had its say this frame.
            Y4NGZCompany.Experience.Diagnostics.LocalInputStateWatchdog.Tick();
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
                    "[Y4NGZCompany] Host destroyed outside application shutdown " +
                    $"(frame={Time.frameCount}, host='{(gameObject != null ? gameObject.name : "<null>")}', " +
                    $"scene='{(gameObject != null ? gameObject.scene.name : "<null>")}'). " +
                    "Ship systems, quota progression, the gameplay-UI publish and every Harmony " +
                    "patch this plugin applied are going down with it.");
            }

            TearDown(_harmony, _log);
        }

        /// <summary>
        /// Idempotent: the first caller (host or the plugin's safety-net OnDestroy) wins.
        /// </summary>
        internal static void TearDown(Harmony harmony, ManualLogSource log)
        {
            if (_tornDown)
                return;
            _tornDown = true;

            try
            {
                Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Shutdown();
                Y4NGZCompany.Bootstrap.TerminalBootstrap.Shutdown();
                Y4NGZCompany.Experience.UITheme.TerminalThemeBridge.Shutdown();
                Y4NGZCompany.Experience.UITheme.VanillaUiThemePolish.Shutdown();
                Y4NGZCompany.Experience.UITheme.GameplayHudMotion.Shutdown();
                Y4NGZCompany.Experience.UITheme.GameplayUiVisibility.Shutdown();
                Y4NGZCompany.Experience.Diagnostics.LocalInputStateWatchdog.Shutdown();
            }
            catch (Exception ex)
            {
                log?.LogWarning($"Y4NGZCompany shutdown warning: {ex.Message}");
            }

            harmony?.UnpatchSelf();
        }
    }
}
