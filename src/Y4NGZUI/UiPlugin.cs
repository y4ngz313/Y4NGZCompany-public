using System;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Y4NGZCore.Lifecycle;
using Y4NGZCore.Modules;
using Y4NGZCompany.Experience.Fonts;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Immersive;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI
{
    [BepInPlugin(Guid, Name, Version)]
    // Hard: Y4NGZUI compiles against Y4NGZCore (palette value types, UiThemeState,
    // PresentationBroker, the tick registry) and must load after it. The version form is a hard
    // dependency too; 1.0.13 is the floor for TurretFocusSignal and the floor Suppress (#1560) and for
    // StationHudHideSignal (#1523 (S2)); 1.0.14 for the Signal and Mint colour presets and the
    // UiPalette Secondary and Ink slots (#1882), HudSuppressionRegistry.ScaleHeld (HUD opacity, #1882 R2b),
    // the Immersive theme package (Core accepts an Immersive package and keeps Immersive as the requested theme),
    // HudThemePackages.RefreshRenderers, which the frame calls when it turns on or off, and
    // TransitAndReportHudHideSignal, which carries [Hide HUD] During Landing, Takeoff And Report to Contracted's report;
    // 1.0.15 for the wipe stamp rule, which draws vanilla's all-dead picture under every theme.
    [BepInDependency("com.y4ngz.core", "1.0.15")]
    // Soft, one-way load order: LCVR finishes VR initialization before our cached HUD/visor decision.
    [BepInDependency("io.daxcess.lcvr", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class UiPlugin : BaseUnityPlugin
    {
        // #660: the centralized UI plugin. New reflection consumers resolve theme types as
        // "Y4NGZUI.<Type>, Y4NGZUI"; already-shipped consumers keep resolving the legacy
        // facade surface in Y4NGZCompany.dll, which forwards here.
        public const string Guid = ModuleHarmonyIds.Ui;
        public const string Name = "Y4NGZUI";
        public const string Version = "1.0.3";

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
        private NativeSettingsRegistry _settingsRegistry;
        private bool _applicationQuitting;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            // #660: the theme switches and the whole player-HUD block (the "06 - UI Theme" section)
            // lived in Contracted's config file until this plugin took the substrate over.
            // Seed our file from the legacy one exactly once so nobody's settings reset.
            MigrateLegacyUiThemeSection();
            // #1523: the retired master switch becomes HUD Theme before anything binds, so the
            // player's old choice is what UiTheme.BindConfig reads (and the old key is not kept
            // alive as a BepInEx orphan). It reads the retired recoloring bool under the old
            // "06 - UI Theme" header, so it runs before that section is renamed. Reloads only when it wrote.
            HudThemeConfigMigration.MigrateSafely(Config, Logger);
            // #1523 (S2): LethalCCTV's retired CCTV-only switch, when saved off, carries over into [Hide HUD] At Stations
            // before it binds. LethalCCTV soft-depends on this plugin's GUID, so this Awake reads its cfg before LethalCCTV's
            // own Awake drops that line. Reloads only when it wrote.
            StationHudConfigMigration.MigrateSafely(Config, Logger);
            // #1523 (S3): "06 - UI Theme" becomes [Theme] and [Elements] (only Show Planet Information survives there), each saved value following its key, and the
            // three retired keys go. Last, so the migrations above still see the old header; before every bind, so the
            // binders read the carried values. Reloads only when it wrote.
            UiConfigSectionMigration.MigrateSafely(Config, Logger);
            // [Hide HUD] During Landing And Takeoff and [Idle Fade] Clock go with their comment blocks, so the merged
            // landing, takeoff and report key binds at its default. After the section renames, before every bind.
            // Reloads only when it wrote.
            HudRetiredKeyMigration.MigrateSafely(Config, Logger);

            // Binds follow the settings page's order, section by section, so the section names match the page (BepInEx 5
            // saves sections alphabetically, not in bind order; keys keep bind order): Theme, Elements, Idle Fade, Hide HUD, Visor FX, Damage Feedback, Scan.
            // The Immersive frame's teardown first: binding HUD Theme as Immersive subscribes its per-frame handler.
            ImmersiveFrame.Install();
            UiTheme.BindConfig(Config);
            // [Theme] Immersive Light, right after HUD Theme (its slider shows on the Theme page under Immersive).
            ImmersiveFrameSettings.BindConfig(Config);
            HudDropoutSettings.BindConfig(Config);
            // #1882 (R2b): [Theme] HUD Scale, right after the theme keys.
            HudScaleSettings.BindConfig(Config);
            // #1882 (R2b): [Theme] HUD Opacity, after HUD Scale.
            HudOpacitySettings.BindConfig(Config);
            // Same ConfigFile, same order as the pre-#660 wiring in Y4NGZCompany's Plugin.Awake:
            // PlayerHudSettings binds the planet information and weight unit keys immediately after the theme block.
            PlayerHudSettings.BindConfig(Config);
            // [Elements]: the clock, the control tips (Control Tips is bound before HudIdleFade.Install reads it for the
            // Always pin), the pickup and scan feedback, the reticle, then UiCoverageSettings' compass and coverage keys.
            ClockVisibilitySettings.BindConfig(Config);
            ClockFormatSettings.BindConfig(Config);
            ControlTipsVisibility.BindConfig(Config);
            VanillaTooltipSettings.BindConfig(Config);
            HudFeedbackSettings.BindConfig(Config);
            ReticleSettings.BindConfig(Config);
            // [Idle Fade]. UiCoverageSettings follows it so [Idle Fade] Chat Idle Opacity lands after Chat.
            HudIdleFadeSettings.BindConfig(Config);
            UiCoverageSettings.BindConfig(Config);
            // [Hide HUD]: At Stations goes out on Core's StationHudHideSignal and During Landing, Takeoff And Report on
            // Core's TransitAndReportHudHideSignal at once, before any station or Contracted's report reads them.
            HudVisibilitySettings.BindConfig(Config);
            PublishHudHideSignal(HudVisibilitySettings.HideHudAtStations, "StationHudHideSignal",
                Y4NGZCore.Modules.Hud.StationHudHideSignal.Set, Y4NGZCore.Modules.Hud.StationHudHideSignal.Reset);
            PublishHudHideSignal(HudVisibilitySettings.HideHudDuringTransitAndReport, "TransitAndReportHudHideSignal",
                Y4NGZCore.Modules.Hud.TransitAndReportHudHideSignal.Set, Y4NGZCore.Modules.Hud.TransitAndReportHudHideSignal.Reset);
            // [Visor FX]: bound before the settings rows and the visor tick read them. Visor Debug View binds only under
            // the pilot (Y4NGZ_PILOT=1), so a player's cfg never holds it; no settings row.
            VisorSettings.BindConfig(Config);
            VisorRainSettings.BindConfig(Config);
            VisorFogSettings.BindConfig(Config);
            VisorBloodSettings.BindConfig(Config);
            VisorBloodSplashSettings.BindConfig(Config);
            // [Helmet]: bound before the Glass depth row, the visor pass, its stages and the helmet sounds read it.
            HelmetSettings.BindConfig(Config);
            VisorPostFxSettings.BindConfig(Config);
            // The pilot-only [Visor FX] Visor Debug Rig trigger, beside the other visor debug keys.
            HelmetRig.BindConfig(Config);
            DangerHudSettings.BindConfig(Config);
            // #1523 (K1): [Scan], bound before the settings rows and the scan read them.
            ScanSettings.BindConfig(Config);
            // #1523 (V2a): the theme bundle beside this DLL; a missing or unreadable one is one
            // warning and every theme keeps its built-in look. Never throws.
            UiThemeBundle.Load(Logger);
            VisorAssets.Load(Logger);
            _settingsRegistry = new NativeSettingsRegistry(message => Logger.LogWarning(message));
            NativeHudSettingsBuiltins.Register(_settingsRegistry);
            // Install rollback before publishing: any later Awake failure still runs this
            // teardown from the plugin's OnDestroy safety net.
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "NativeHudSettings",
                () =>
                {
                    ModuleCapabilityRegistry.Unregister(NativeSettingsRegistry.CapabilityId, _settingsRegistry);
                    NativeHudColorSettings.Shutdown();
                    _settingsRegistry.Shutdown();
                });
            NativeHudColorSettings.Initialize(_settingsRegistry);
            ModuleCapabilityRegistry.Register(NativeSettingsRegistry.CapabilityId, _settingsRegistry);
            // #1523 (H6): Hairline ships unconditionally. It registers after the bundle loaded (its
            // availability follows the bundle: an incomplete theme is registered but never offered) and
            // after the Theme row subscribed to HudThemePackages.Changed (so the row offers it).
            // Unregistering is a theme change back to Vanilla, so its teardown takes the theme-systems
            // slot, below every HUD surface's and the Theme row's: whatever reacts to the change is
            // still alive. Registered before VanillaUiThemePolish's entry, the equal-order tiebreak
            // also runs it while the stock hand-back tint is installed. Installed in the same step as
            // the registration, so the partial-Awake safety net unwinds it too.
            var hairline = new HairlineThemePackage();
            if (HudThemePackages.Register(hairline))
            {
                ModuleTickRegistry.RegisterTeardown(
                    ModuleHarmonyIds.Ui,
                    ModuleTeardownOrder.VanillaUiThemePolish,
                    "HairlineThemePackage",
                    () => HudThemePackages.Unregister(hairline));
            }
            // Immersive ships beside Hairline with the same availability (outside VR, Hairline's prefabs complete), the
            // same teardown slot and the same registration-time rollback.
            var immersive = new ImmersiveThemePackage(ThemeBundlePrefabAssets.Instance, ImmersiveSurfaces.Live);
            if (HudThemePackages.Register(immersive))
            {
                ModuleTickRegistry.RegisterTeardown(
                    ModuleHarmonyIds.Ui,
                    ModuleTeardownOrder.VanillaUiThemePolish,
                    "ImmersiveThemePackage",
                    () => HudThemePackages.Unregister(immersive));
            }
            HudThemeFallbackNotice.Install(Logger);

            var hostObject = new GameObject(HostObjectName)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            UnityEngine.Object.DontDestroyOnLoad(hostObject);
            _host = hostObject.AddComponent<Y4NGZUIHost>();
            CoroutineHost = _host;
            // #1523 (H6): the pilot's config hot-switch watcher. Needs the host object (it runs there)
            // and starts only under Y4NGZ_PILOT=1. Stopped first at teardown, before any theme system.
            if (PilotConfigReload.StartIfPilot(_host, Config, Logger))
            {
                ModuleTickRegistry.RegisterTeardown(
                    ModuleHarmonyIds.Ui,
                    ModuleTeardownOrder.ThemeObservers,
                    "PilotConfigReload",
                    PilotConfigReload.Stop);
            }

            _harmony = new Harmony(Guid);
            ScanRenderer.Install(_harmony);
            _harmony.PatchAll(typeof(VanillaUiThemeHudStartPatch));
            _harmony.PatchAll(typeof(NativePlayerHudStartPatch));
            PatchOptional(typeof(VitalsHealthCuePatch));
            PatchOptional(typeof(VitalsGetItemCuePatch));
            _harmony.PatchAll(typeof(VanillaUiThemePerformanceReportPatch));
            _harmony.PatchAll(typeof(NativeHudColorQuickMenuPatch));
            _harmony.PatchAll(typeof(NativeHudColorMainMenuPatch));
            _harmony.PatchAll(typeof(NativeHudColorSavePatch));
            _harmony.PatchAll(typeof(NativeHudColorDiscardPatch));
            _harmony.PatchAll(typeof(NativeHudColorResetPatch));
            // #1884 (R2b): optional; without it the HUD page's Back drops its edits but never clears the unsaved flag.
            NativeHudColorSettings.InstallMarkHook(_harmony);
            NotificationRenderer.Install(_harmony);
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
            _harmony.PatchAll(typeof(ClockRendererHudStartPatch));
            _harmony.PatchAll(typeof(ClockRendererSetClockPatch));
            _harmony.PatchAll(typeof(ClockRendererSetClockVisiblePatch));
            PatchOptional(typeof(ClockQuotaVisibleWriterPatch), ClockQuotaVisibleWriterPatch.NotInstalled);
            PatchOptional(typeof(VanillaHudElementAlphaWriterPatch), VanillaHudElementAlphaWriterPatch.NotInstalled);
            _harmony.PatchAll(typeof(ChatCoverageHudStartPatch));
            _harmony.PatchAll(typeof(StatusTextCoverageHudStartPatch));
            HotbarRenderer.Install(_harmony);
            PickupRowsHud.Install(_harmony);
            DeskSaleSurfaces.Install(_harmony);
            // #1523 (H3): the round-end frame's slots, cued from vanilla's round-end calls; subscribes
            // the theme-package and ownership listeners and resolves nothing here.
            RoundEndThemePatches.Install(_harmony);

            // #1614 (S5): the weight counter and new-scrap pulses and the scan marker fade-in, moved here from Upgrades.
            _harmony.PatchAll(typeof(HudFeedbackPatches));
            WeightUnitReadout.Install(_harmony);
            GameplayUiVisibility.Initialize();
            GameplayHudMotion.Initialize();
            VanillaUiThemePolish.Initialize();
            CompassCoverage.Initialize();
            ClockRenderer.Initialize();
            ChatCoverage.Initialize();
            StatusTextCoverage.Initialize();
            // After the coverage modules: it installs the probes they read, and its own detection
            // is lazy, so the ordering here only fixes who owns the delegates.
            ModCompatArbitration.Initialize();
            // #1523: subscribes the vitals controller's hot-switch to ownership changes. Subscribing
            // resolves nothing; ownership is first queried at HUDManager.Start, never in Awake.
            NativePlayerHudController.Initialize();
            // #1631 (SB1): the Hide HUD rows' holds. Before the publish's tick, so a window that opens or closes
            // in its tick is published in the same frame.
            HudHideHolds.Install(_harmony);
            // #1631 (SB1): the visor rows' tick; both keys default to the vanilla visor and cracks, so it idles.
            VisorDriver.Install(_harmony);
            // #1789 (S1): [Damage Feedback]'s tick and the damage-source patches; off, nothing is built and a tick is one bool read.
            DangerFeedbackDriver.Install(_harmony);
            // #1789 (W5-F): the visor fog simulation and its steam-valve patch; registered before the post-process host so
            // its tick runs first and the host reads this frame's fog. The row defaults off, so it simulates nothing.
            VisorFogStage.Install(_harmony);
            // #1789 (W5-A): the visor post-process host, one custom pass on the local gameplay camera; it copies and draws
            // only while a stage is active, and the Glass stage is active at the default settings. #1789 (W5-B): its Blood stage is the visor blood.
            VisorPostFxHost.Install(_harmony);
            // The helmet's own sounds and the muffle patch, after the host so its tick reads this frame's fog breath. With
            // helmet immersion off or Helmet Sound 0 it builds and loads nothing; with helmet immersion
            // off or Muffle 0 the patch writes nothing.
            HelmetAudio.Install(_harmony);
            // The HUD theme sounds' driver: five voices on one object and every clip requested now, so they have loaded
            // before the first hit, fear, insanity, typing or death sound needs them; no tick.
            HudThemeAudio.Install();
            // The helmet's inertia: the local visor and the glass sway as one body, stepped once a frame after every LateUpdate
            // (willRenderCanvases); patches the local player's LateUpdate and landing. With helmet immersion off or Glass Depth 0
            // it writes nothing; at Helmet Sway 0 it holds the visor on its target pose.
            HelmetRig.Install(_harmony);
            // #1523 G3d: the theme's loading cover; HudHideHolds' landing patches arm it.
            LoadingScreenHud.Install();
            // The death screen; its tick must stay registered after Loading's so the death layer is placed after Loading's raise.
            DeathScreenHud.Install(_harmony);
            // #1523 B1: Hairline's boot line over vanilla's SYSTEMS ONLINE banner; binds at HUDManager.Start.
            HairlineBootLineHud.Install(_harmony);

            // The Immersive frame's boot line over the same banner, and the frame's turn-on; both arm at HUDManager.Start.
            ImmersiveBootHud.Install(_harmony);

            // Same tick the pre-#660 Contracted host registered, same order constant, new owner.
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "GameplayUiVisibility",
                () => GameplayUiVisibility.PublishCurrentState());
            // #1631: the idle fade's tick, registered in the same slot right after the publish, so it reads
            // the gate this frame settled on.
            HudIdleFade.Install(_harmony);
            // #1882 (R2b): the HUD scale's tick, in the same slot.
            HudScale.Install();
            // HUD opacity's setting watch, the hit dip and the planet-card tick, after the idle fade's in the same slot.
            HudOpacity.Install();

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
        /// #1523 (S3): installs one of the group-1 binding hooks. Each is optional: a game update that
        /// moves its target costs that hook alone, with one warning, and Awake goes on.
        /// <paramref name="failed"/> marks a capture not installed, since a throw may follow a
        /// transpiler that already matched, and its consumer then runs degraded.
        /// </summary>
        private void PatchOptional(Type patch, Action failed = null)
        {
            try
            {
                _harmony.PatchAll(patch);
            }
            catch (Exception e)
            {
                failed?.Invoke();
                Logger.LogWarning($"Y4NGZUI: {patch.Name} was not applied ({e.GetType().Name}: {e.Message}); "
                    + "its theme prefab binding runs degraded.");
            }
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
        /// Systems, Contracted, Monitor Takeover, the former terminal plugin, BetterArmory and Upgrades all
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

        /// <summary>
        /// Publishes a [Hide HUD] entry on its Core signal, now and on every change of the entry: <c>At Stations</c> on
        /// <see cref="Y4NGZCore.Modules.Hud.StationHudHideSignal"/> for every station owner (the terminal and turret claims
        /// here, LethalCCTV, Ship Systems' no-UI turret fallback, Y4NGZUpgrades), and <c>During Landing, Takeoff And
        /// Report</c> on <see cref="Y4NGZCore.Modules.Hud.TransitAndReportHudHideSignal"/> for Contracted's performance
        /// report. The rollback goes in first, so a later Awake failure unpublishes too. At teardown it runs in the
        /// visibility publish's slot, after HudHideHolds has let go of its claims and stopped listening: the entry is let
        /// go and the signal returns to unpublished, so an owner that outlives this plugin reads what it reads without
        /// it. Never ForceRestoreAll: each owner releases its own holder.
        /// </summary>
        private static void PublishHudHideSignal(ConfigEntry<bool> entry, string label, Action<bool> set, Action reset)
        {
            if (entry == null)
                return;

            EventHandler changed = (sender, args) => set(entry.Value);
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayUiVisibility,
                label,
                () =>
                {
                    entry.SettingChanged -= changed;
                    reset();
                });
            entry.SettingChanged += changed;
            set(entry.Value);
        }


        private static void ShutdownGameplayPresentationSurfaces()
        {
            NotificationRenderer.Teardown();
            // First: retracts the probes the coverage modules and the visibility gate read, so
            // nothing below is torn down while an arbitration answer is still reachable.
            ModCompatArbitration.Shutdown();
            ScanRenderer.Shutdown();
            NativePlayerHudController.Shutdown();
            Y4ngzPromptOverlay.Shutdown();
            ContractHudLayoutBridge.Reset();
            DirectionalDamageHud.DestroyInstance();
            PlayerDangerHud.DestroyInstance();
            CombatReticlePlayerPatch.Reset();
            CombatReticleProvider.Reset();
            HotbarAmmoProvider.Reset();
            CompassCoverage.Shutdown();
            ClockRenderer.Shutdown();
            ChatCoverage.Shutdown();
            StatusTextCoverage.Shutdown();
            HotbarRenderer.Teardown();
            // #1614 (S5): running pulses land on their base and scan markers go back to full alpha.
            HudFeedback.Shutdown();
            DeskSaleSurfaces.Teardown();
            PickupRowsHud.Teardown();
            // #1523 (H3): every round-end attachment restores its vanilla page before Hairline
            // unregisters and the theme bundle unloads.
            RoundEndThemePatches.Teardown();
            // #1631 (SB1): a gate fade in flight lands at once; the gate stops publishing after this.
            GameplayHudHost.LandTransition();
        }
        /// <summary>
        /// One-time seed of this plugin's config file from Contracted's. Runs only while our
        /// file does not yet hold the block (<see cref="UiConfigSectionMigration.HoldsUiThemeBlock"/>: the old
        /// header, [Theme] or the [Player HUD] an earlier build wrote), so a user edit of the new file is never overwritten, a profile
        /// without Contracted binds plain defaults, and the renamed section is not seeded again
        /// on every launch. Raw text append plus <c>Config.Reload()</c>, so every entry keeps BepInEx's own parsing.
        /// </summary>
        private void MigrateLegacyUiThemeSection()
        {
            const string SectionHeader = "[" + UiConfigSectionMigration.LegacyThemeSection + "]";
            try
            {
                string ownPath = Config.ConfigFilePath;
                string legacyPath = Path.Combine(
                    Path.GetDirectoryName(ownPath) ?? string.Empty, "com.y4ngz.company.cfg");
                if (!File.Exists(legacyPath))
                    return;
                if (File.Exists(ownPath)
                    && UiConfigSectionMigration.HoldsUiThemeBlock(File.ReadAllText(ownPath)))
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
                Logger.LogInfo("Migrated the \"" + UiConfigSectionMigration.LegacyThemeSection + "\" section from com.y4ngz.company.cfg.");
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
                    + "The vitals driver, prompt overlay, danger feedback, reticle and every Harmony "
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
            // After RunTeardown has run every Y4NGZUI surface teardown, so nothing still draws with
            // a theme font or sprite when the bundle unloads, nor with an underlaid text material when the
            // copies go; before the Harmony early return, so the safety-net path for a partial Awake
            // unloads it too.
            VanillaFonts.ReleaseAllUnderlaid();
            UiThemeBundle.Unload();
            VisorAssets.Unload();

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
