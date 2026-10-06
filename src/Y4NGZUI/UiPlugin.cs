using System;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    [BepInPlugin(Guid, Name, Version)]
    // Hard: Y4NGZUI compiles against Y4NGZCore (palette value types, UiThemeState,
    // PresentationBroker, the tick registry) and must load after it.
    [BepInDependency("com.y4ngz.core", BepInDependency.DependencyFlags.HardDependency)]
    public sealed class UiPlugin : BaseUnityPlugin
    {
        // #660: the centralized UI plugin. New reflection consumers resolve theme types as
        // "Y4NGZUI.<Type>, Y4NGZUI"; already-shipped consumers keep resolving the legacy
        // facade surface in Y4NGZCompany.dll, which forwards here.
        public const string Guid = ModuleHarmonyIds.Ui;
        public const string Name = "Y4NGZUI";
        public const string Version = "1.0.0";

        internal static UiPlugin Instance { get; private set; }
        internal static ManualLogSource Log { get; private set; }

        internal const string HostObjectName = "Y4NGZUI_Host";

        /// <summary>
        /// The MonoBehaviour anything in this assembly should run a coroutine on. Never the
        /// plugin component itself: it lives on BepInEx's shared, externally destroyable
        /// manager object (see the #393 note in Y4NGZCompany's Plugin.Awake); this one is ours.
        /// </summary>
        internal static MonoBehaviour CoroutineHost { get; private set; }

        private Harmony _harmony;
        private Y4NGZUIHost _host;
        private bool _applicationQuitting;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            // #660: the "06 - UI Theme" section (theme switches + the whole player-HUD block)
            // lived in Contracted's config file until this plugin took the substrate over.
            // Seed our file from the legacy one exactly once so nobody's settings reset.
            MigrateLegacyUiThemeSection();

            UiTheme.BindConfig(Config);
            // Same ConfigFile, same order as the pre-#660 wiring in Y4NGZCompany's Plugin.Awake:
            // the player HUD settings block binds immediately after the theme block.
            PlayerHudSettings.BindConfig(Config);
            DangerHudSettings.BindConfig(Config);
            ReticleSettings.BindConfig(Config);
            UiCoverageSettings.BindConfig(Config);

            var hostObject = new GameObject(HostObjectName)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            UnityEngine.Object.DontDestroyOnLoad(hostObject);
            _host = hostObject.AddComponent<Y4NGZUIHost>();
            CoroutineHost = _host;

            _harmony = new Harmony(Guid);
            _harmony.PatchAll(typeof(VanillaUiThemeHudStartPatch));
            _harmony.PatchAll(typeof(NativePlayerHudStartPatch));
            _harmony.PatchAll(typeof(VanillaUiThemeScanPatch));
            _harmony.PatchAll(typeof(VanillaUiThemeDisplayTipPatch));
            _harmony.PatchAll(typeof(VanillaUiThemePerformanceReportPatch));
            _harmony.PatchAll(typeof(VanillaUiThemeHotbarSlotPatch));
            _harmony.PatchAll(typeof(VanillaUiThemeTerminalStartPatch));
            _harmony.PatchAll(typeof(VanillaUiThemeTerminalLoadNodePatch));
            _harmony.PatchAll(typeof(TerminalThemeFocusPatch));
            _harmony.PatchAll(typeof(NativeHudColorQuickMenuPatch));
            _harmony.PatchAll(typeof(NativeHudColorMainMenuPatch));
            _harmony.PatchAll(typeof(NativeHudColorSavePatch));
            _harmony.PatchAll(typeof(NativeHudColorDiscardPatch));
            _harmony.PatchAll(typeof(NativeHudColorResetPatch));
            _harmony.PatchAll(typeof(GameplayUiSessionPatches));
            _harmony.PatchAll(typeof(GameplayUiPauseOpenPatch));
            _harmony.PatchAll(typeof(GameplayUiPauseClosePatch));
            _harmony.PatchAll(typeof(Y4ngzPromptStartPatch));
            _harmony.PatchAll(typeof(Y4ngzPromptSinglePatch));
            _harmony.PatchAll(typeof(Y4ngzPromptMultiplePatch));
            _harmony.PatchAll(typeof(Y4ngzPromptCursorPatch));
            _harmony.PatchAll(typeof(Y4ngzPromptTickPatch));
            _harmony.PatchAll(typeof(CombatReticlePlayerPatch));
            _harmony.PatchAll(typeof(CompassCoverageHudStartPatch));
            _harmony.PatchAll(typeof(ChatCoverageHudStartPatch));
            _harmony.PatchAll(typeof(StatusTextCoverageHudStartPatch));

            GameplayUiVisibility.Initialize();
            GameplayHudMotion.Initialize();
            VanillaUiThemePolish.Initialize();
            TerminalThemeBridge.Initialize();
            CompassCoverage.Initialize();
            ChatCoverage.Initialize();
            StatusTextCoverage.Initialize();
            // After the coverage modules: it installs the probes they read, and its own detection
            // is lazy, so the ordering here only fixes who owns the delegates.
            ModCompatArbitration.Initialize();

            // Same tick the pre-#660 Contracted host registered, same order constant, new owner.
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "GameplayUiVisibility",
                () => GameplayUiVisibility.PublishCurrentState());

            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.TerminalThemeBridge,
                "TerminalThemeBridge",
                TerminalThemeBridge.Shutdown);
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.VanillaUiThemePolish,
                "VanillaUiThemePolish",
                VanillaUiThemePolish.Shutdown);
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "GameplayHudSurfaces",
                ShutdownGameplayPresentationSurfaces);
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudMotion,
                "GameplayHudMotion",
                GameplayHudMotion.Shutdown);
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayUiVisibility,
                "GameplayUiVisibility",
                GameplayUiVisibility.Shutdown);

            // Only now that every patch is applied and every system is initialized does the host
            // start ticking and become responsible for this owner's teardown.
            _host.Activate(_harmony, Logger);

            Log.LogInfo($"{Name} {Version} loaded.");
        }

        /// <summary>
        /// Safety net only, and it must stay one. The real teardown lives on
        /// <see cref="Y4NGZUIHost"/>; this runs the same sequence solely for the cases that host
        /// cannot cover.
        ///
        /// <para><b>It must NOT tear down while the host is alive (#670).</b> Same defect, same
        /// shape, as the ones already diagnosed on <c>ShipSystemsPlugin.OnDestroy</c> and
        /// <c>Y4NGZCompany.Plugin.OnDestroy</c> — and this one was observed live. This component
        /// rides on BepInEx's shared <c>BepInEx_Manager</c> object, which with the BepInEx default
        /// <c>Chainloader/HideManagerGameObject=false</c> is reachable by
        /// <c>GameObject.Find("BepInEx_Manager")</c> and is destroyed outright by some mods'
        /// cleanup. In the nine-package split profile that happened at <c>frame=0</c>: Ship
        /// Systems, Contracted, Monitor Takeover, Terminal Upgrades, BetterArmory and Upgrades all
        /// logged their guarded "nothing was torn down" warning, while this plugin — which had no
        /// guard — ran <see cref="ModuleTickRegistry.RunTeardown"/> and
        /// <c>Harmony.UnpatchSelf</c> and stripped every Y4NGZUI patch before the first frame. The
        /// host object survived and went on pumping the registry, so the plugin looked alive
        /// (loaded, ticking, no exceptions) and rendered nothing for the whole session.</para>
        ///
        /// <para>The three reachable branches are the same three the sibling plugins document:
        /// the host already tore down; a live, activated host (leave everything applied); or no
        /// host / a host that never reached <see cref="Y4NGZUIHost.Activate"/>, which is the only
        /// path that can unwind a partial <c>Awake</c>.</para>
        /// </summary>
        private void OnApplicationQuit()
        {
            _applicationQuitting = true;
        }

        private void OnDestroy()
        {
            if (Y4NGZUIHost.HasTornDown)
                return;

            // Unity's overloaded null: a destroyed host compares equal to null and falls through
            // to the real teardown below. So does a host that exists but never reached Activate -
            // nothing else will ever tear that state down. Only a LIVE, ACTIVATED host means "the
            // plugin is still running and this is not a shutdown".
            if (_host != null && _host.IsActivated)
            {
                // On an ordinary application quit Unity may destroy BepInEx's manager object -
                // and this component with it - before it reaches the host, so this branch is on
                // the normal exit path too. Warning there would put a false alarm in every log.
                if (_applicationQuitting)
                {
                    Logger.LogDebug(
                        "[Y4NGZUI] Plugin component destroyed during application quit; "
                        + $"'{HostObjectName}' is still alive and owns the shutdown.");
                    return;
                }

                Logger.LogWarning(
                    "[Y4NGZUI] The plugin component's GameObject was destroyed mid-session "
                    + $"(frame={Time.frameCount}; BepInEx [Chainloader] HideManagerGameObject is "
                    + "false, so BepInEx_Manager is destroyable by any mod's Find-based cleanup). "
                    + $"'{HostObjectName}' is alive, so nothing was torn down: the tick "
                    + "registrations and every Harmony patch this plugin applied remain ACTIVE and "
                    + "the HUD continues normally.");
                return;
            }

            Y4NGZUIHost.TearDown(_harmony, Logger);
        }


        private static void ShutdownGameplayPresentationSurfaces()
        {
            // First: retracts the probes the coverage modules and the visibility gate read, so
            // nothing below is torn down while an arbitration answer is still reachable.
            ModCompatArbitration.Shutdown();
            Y4ngzPromptOverlay.Shutdown();
            ContractHudLayoutBridge.Reset();
            DirectionalDamageHud.DestroyInstance();
            PlayerDangerHud.DestroyInstance();
            CombatReticlePlayerPatch.Reset();
            CombatReticleProvider.Reset();
            CompassCoverage.Shutdown();
            ChatCoverage.Shutdown();
            StatusTextCoverage.Shutdown();
        }
        /// <summary>
        /// One-time seed of this plugin's config file from Contracted's. Runs only while our
        /// file does not yet contain the section, so a user edit of the new file is never
        /// overwritten and a profile without Contracted binds plain defaults. Raw text append
        /// plus <c>Config.Reload()</c>, so every entry keeps BepInEx's own parsing.
        /// </summary>
        private void MigrateLegacyUiThemeSection()
        {
            const string SectionHeader = "[06 - UI Theme]";
            try
            {
                string ownPath = Config.ConfigFilePath;
                string legacyPath = Path.Combine(
                    Path.GetDirectoryName(ownPath) ?? string.Empty, "com.y4ngz.company.cfg");
                if (!File.Exists(legacyPath))
                    return;
                if (File.Exists(ownPath)
                    && File.ReadAllText(ownPath).Contains(SectionHeader))
                    return;

                string[] legacyLines = File.ReadAllLines(legacyPath);
                var section = new StringBuilder();
                bool inSection = false;
                foreach (string line in legacyLines)
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("[", StringComparison.Ordinal))
                        inSection = string.Equals(trimmed, SectionHeader, StringComparison.Ordinal);
                    if (inSection)
                        section.AppendLine(line);
                }

                if (section.Length == 0)
                    return;

                File.AppendAllText(ownPath, Environment.NewLine + section);
                Config.Reload();
                Logger.LogInfo("Migrated the \"06 - UI Theme\" section from com.y4ngz.company.cfg.");
            }
            catch (Exception e)
            {
                Logger.LogWarning($"Could not migrate legacy UI theme config: {e.Message}");
            }
        }
    }

    /// <summary>
    /// Self-owned host: pumps the shared tick registry (frame-deduplicated, so co-installed
    /// Y4NGZ hosts never double-run a subscriber) and owns this plugin's teardown moment.
    /// </summary>
    internal sealed class Y4NGZUIHost : MonoBehaviour
    {
        private static bool _tornDown;

        private Harmony _harmony;
        private ManualLogSource _log;
        private bool _activated;
        private bool _applicationQuitting;

        /// <summary>True once this plugin's shutdown sequence has run, from either owner.</summary>
        internal static bool HasTornDown => _tornDown;

        /// <summary>
        /// True once <see cref="Activate"/> has run — i.e. once <c>Awake</c> finished and this
        /// host became responsible for the tick and the teardown. Read by
        /// <see cref="UiPlugin.OnDestroy"/> to tell "the shared BepInEx manager object died under
        /// a running plugin" (true: leave everything applied) from "Awake threw after creating the
        /// host but before activating it" (false: the safety net must unwind it).
        /// </summary>
        internal bool IsActivated => _activated;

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
                    "[Y4NGZUI] Host destroyed outside application shutdown "
                    + $"(frame={Time.frameCount}, host='{(gameObject != null ? gameObject.name : "<null>")}', "
                    + $"scene='{(gameObject != null ? gameObject.scene.name : "<null>")}'). "
                    + "The player HUD, prompt overlay, danger feedback, reticle and every Harmony "
                    + "patch this plugin applied are going down with it.");
            }

            TearDown(_harmony, _log);
        }

        /// <summary>
        /// Idempotent: the first caller (this host or the plugin's safety-net OnDestroy) wins.
        /// One Harmony owner, one <c>UnpatchSelf</c> — never another plugin's id.
        /// </summary>
        internal static void TearDown(Harmony harmony, ManualLogSource log)
        {
            if (_tornDown)
                return;
            _tornDown = true;

            ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.Ui);

            if (harmony == null)
                return;

            try
            {
                harmony.UnpatchSelf();
            }
            catch (Exception ex)
            {
                log?.LogWarning(
                    "Y4NGZUI shutdown warning: UnpatchSelf failed for Harmony id "
                    + $"'{harmony.Id}': {ex.Message}");
            }
        }
    }
}
