using System;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// Runtime host of one Y4NGZ plugin: pumps <see cref="ModuleTickRegistry"/> every frame and
    /// owns the plugin's teardown.
    ///
    /// <para>It rides on the plugin's own hide-flagged, <c>DontDestroyOnLoad</c> GameObject
    /// (<see cref="Create"/>) rather than BepInEx's shared manager object, which
    /// <c>GameObject.Find("BepInEx_Manager")</c> reaches and another mod's cleanup can therefore
    /// destroy. Losing the host stops the tick and unpatches the plugin, so a destroy outside
    /// application shutdown is logged as an error.</para>
    ///
    /// <para><typeparamref name="THost"/> is the concrete host, so each host type has its own
    /// teardown latch. One latch for every plugin would let the first host to die mark the
    /// others torn down while they still run.</para>
    ///
    /// <para>The concrete host writes a static <c>TearDown(Harmony, ManualLogSource)</c> from
    /// <see cref="BeginTearDown"/>, <see cref="ModuleTickRegistry.RunTeardown"/> for its own
    /// owner id, its plugin's extra shutdown steps and <see cref="UnpatchSelf"/>. It is static
    /// because the plugin's <c>OnDestroy</c> safety net calls it when no activated host
    /// exists.</para>
    /// </summary>
    internal abstract class PluginHost<THost> : MonoBehaviour
        where THost : PluginHost<THost>
    {
        private static bool _tornDown;

        private Harmony _harmony;
        private ManualLogSource _log;
        private bool _activated;
        private bool _applicationQuitting;

        /// <summary>True once this plugin's shutdown sequence has run, from either owner.</summary>
        internal static bool HasTornDown => _tornDown;

        /// <summary>
        /// True once <see cref="Activate"/> has run: the plugin's <c>Awake</c> finished and this
        /// host owns the tick and the teardown. The plugin's <c>OnDestroy</c> reads it to tell the
        /// shared manager object dying under a running plugin (true: leave everything applied)
        /// from an <c>Awake</c> that threw after creating the host (false: the plugin tears the
        /// partial state down, because this host's <c>OnDestroy</c> returns early).
        /// </summary>
        internal bool IsActivated => _activated;

        /// <summary>Package name that tags the host's destroy error, e.g. <c>Y4NGZShipSystems</c>.</summary>
        protected abstract string Package { get; }

        /// <summary>Last sentence of the destroy error: what goes down with the host.</summary>
        protected abstract string DestroyedEffect { get; }

        /// <summary>
        /// Creates the host on a new GameObject named <paramref name="objectName"/>, hidden from
        /// <c>GameObject.Find</c> and kept across scene loads.
        /// </summary>
        internal static THost Create(string objectName)
        {
            var hostObject = new GameObject(objectName)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            UnityEngine.Object.DontDestroyOnLoad(hostObject);
            return hostObject.AddComponent<THost>();
        }

        /// <summary>Starts the tick and hands this host the teardown; the last step of the plugin's <c>Awake</c>.</summary>
        internal void Activate(Harmony harmony, ManualLogSource log)
        {
            _harmony = harmony;
            _log = log;
            _activated = true;
        }

        /// <summary>Runs the concrete host's static <c>TearDown</c>.</summary>
        protected abstract void TearDownPlugin(Harmony harmony, ManualLogSource log);

        /// <summary>
        /// Latches this host type's teardown: true for the first caller (the host or the plugin's
        /// safety net), false for every later one.
        /// </summary>
        protected static bool BeginTearDown()
        {
            if (_tornDown)
                return false;
            _tornDown = true;
            return true;
        }

        /// <summary>
        /// Removes the patches of <paramref name="harmony"/>'s own id only, never another plugin's.
        /// A null Harmony, left by an <c>Awake</c> that failed before creating it, is skipped.
        /// </summary>
        protected static void UnpatchSelf(Harmony harmony, ManualLogSource log, string package)
        {
            if (harmony == null)
                return;

            try
            {
                harmony.UnpatchSelf();
            }
            catch (Exception ex)
            {
                log?.LogWarning(
                    package + " shutdown warning: UnpatchSelf failed for Harmony id "
                    + $"'{harmony.Id}': {ex.Message}");
            }
        }

        /// <summary>
        /// Pumps <see cref="ModuleTickRegistry"/>. Every installed plugin's host pumps it, because
        /// any one plugin can be the only one installed; <see cref="ModuleTickRegistry.Tick(int)"/>
        /// runs the subscribers at most once per <c>Time.frameCount</c>, in
        /// <see cref="ModuleTickOrder"/>, from whichever host reaches it first.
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
                    $"[{Package}] Host destroyed outside application shutdown " +
                    $"(frame={Time.frameCount}, host='{(gameObject != null ? gameObject.name : "<null>")}', " +
                    $"scene='{(gameObject != null ? gameObject.scene.name : "<null>")}'). " +
                    DestroyedEffect);
            }

            TearDownPlugin(_harmony, _log);
        }
    }
}
