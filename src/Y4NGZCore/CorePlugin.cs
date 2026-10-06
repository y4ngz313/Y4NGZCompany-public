using System;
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
    public sealed class CorePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.y4ngz.core";
        public const string PluginName = "Y4NGZCore";
        public const string PluginVersion = "1.0.10";

        public static CorePlugin Instance { get; private set; }

        public static ManualLogSource Log { get; private set; }

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            // The neutral module-contract layer under Y4NGZCore.Modules is plain BCL so the
            // off-engine regression harnesses can execute it, so it cannot reach BepInEx by
            // itself. Point its warning sink at this plugin's logger; with no sink installed
            // its warnings are dropped, which is correct off-engine and wrong in a profile.
            Modules.ModuleDiagnostics.WarningSink = message => Log.LogWarning(message);
            // #165: shop-item registration and day rollover must remain safe without
            // the optional custom terminal. Both consumers already depend on Core.
            Y4NGZCompany.ShipSystems.ShipTerminal.TerminalSalesCapacity.Initialize();
            // #610: the surface arbiter has to hear about ship refits, or an owner that held a
            // monitor surface across one silently stops being on screen. Subscribing here means
            // it is listening before any layout owner can publish, and in a profile with no
            // layout owner the subscription simply never fires.
            Modules.Monitor.MonitorArbiter.SubscribeToShipLayout();
            // #666: the presentation scopes (external/primary takeover, quota presentation)
            // are Core state now that their two consumers live in different plugins; the thin
            // capability sinks over them register here so a takeover coordinates whichever
            // subset of the split ship plugins is installed.
            Modules.ShipSystems.ShipPresentationScopes.RegisterCapabilities();
            Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
            ReportUnitySerializationHealth();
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
