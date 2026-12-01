using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W4-F): BloodVFX's gore signal for <c>[Visor FX] Visor Blood Splash</c>, read from Y4NGZBloodFX by name: an
    /// optional sibling, never a compile-time reference. On the first frame both visor blood rows are on it finds
    /// <c>BloodFXGoreSignal</c> and binds it through <see cref="VisorBloodSplashBinding"/> (#1882): the tint pair, so a
    /// creature's blood lands in its colour; else the gib-flag pair (#1863), whose splashes are all the authored red; else
    /// the plain pair, whose bursts also all take the ordinary rule. BloodVFX raises the signal once per burst it renders
    /// on this machine, so every peer splashes its own visor from its own bursts: no network traffic, nothing to sync,
    /// late join included. The first subscribe logs one Info line naming the pair and the BloodVFX version; absent,
    /// unresolved or throwing, the splash does nothing, logs one warning and is never retried.
    /// </summary>
    internal static class VisorBloodSplashBridge
    {
        private const string PluginGuid = "com.y4ngz.bloodfx";
        private const string AssemblyName = "Y4NGZBloodFX";
        private const string TypeName = "Y4NGZCompany.Experience.BloodFX.BloodFXGoreSignal";
        private const string NotSubscribed = "not subscribed to BloodFXGoreSignal: ";

        private static readonly VisorBloodSplashRateGate Gate = new VisorBloodSplashRateGate();

        private static bool _resolved;
        private static bool _reported;
        private static bool _bindLogged;
        private static bool _goreWarned;
        private static bool _subscribed;
        private static string _bloodVfxVersion;
        // The pair bound for the session, holding the one handler delegate, so Unsubscribe removes exactly what
        // Subscribe added; null before Resolve and once disabled.
        private static VisorBloodSplashBinding _binding;

        /// <summary>
        /// Called every visor post-process tick from the Blood stage's <c>IsActive</c> (Show Visor on, ImmersiveVisor
        /// absent, a camera) with whether both visor blood rows are on: subscribes when wanted, unsubscribes when not.
        /// The subscription outlives round and session resets; only this and <see cref="Shutdown"/> change it.
        /// </summary>
        internal static void Sync(bool wanted)
        {
            if (wanted == _subscribed)
                return;

            if (!wanted)
            {
                Unsubscribe();
                return;
            }

            if (!_resolved)
                Resolve();

            VisorBloodSplashBinding binding = _binding;
            if (binding == null)
                return;

            try
            {
                _subscribed = binding.Subscribe();
            }
            catch (Exception e)
            {
                Disable($"{NotSubscribed}{binding.SubscribeName} threw ({e.GetType().Name}: {e.Message})");
                return;
            }

            // Once per session: a resubscribe after a row toggle stays quiet.
            if (!_subscribed || _bindLogged)
                return;

            _bindLogged = true;
            UiPlugin.Log?.LogInfo(binding.Kind switch
            {
                VisorBloodSplashBindingKind.Tint =>
                    $"[VisorBloodSplash] subscribed to BloodFXGoreSignal.{binding.SubscribeName} (BloodVFX {_bloodVfxVersion})",
                VisorBloodSplashBindingKind.GibFlag =>
                    $"[VisorBloodSplash] subscribed to BloodFXGoreSignal.{binding.SubscribeName} (BloodVFX {_bloodVfxVersion}, no tint: every splash is the authored red)",
                _ =>
                    $"[VisorBloodSplash] subscribed to BloodFXGoreSignal.{binding.SubscribeName} (BloodVFX {_bloodVfxVersion}, no gib flag or tint: gib bursts use the ordinary rule and every splash is the authored red)",
            });
        }

        /// <summary>Teardown: drops the subscription and the rate history.</summary>
        internal static void Shutdown()
        {
            if (_subscribed)
                Unsubscribe();
            Gate.Reset();
        }

        /// <summary>A revive, round end or left lobby (the Blood stage's <c>Reset</c>): the next splash lands at once. The subscription stays.</summary>
        internal static void ResetRate() => Gate.Reset();

        private static void Unsubscribe()
        {
            VisorBloodSplashBinding binding = _binding;
            _subscribed = false;
            if (binding == null)
                return;

            try
            {
                binding.Unsubscribe();
            }
            catch (Exception e)
            {
                Disable($"BloodFXGoreSignal.{binding.UnsubscribeName} threw ({e.GetType().Name}: {e.Message})");
            }
        }

        private static void Resolve()
        {
            _resolved = true;
            try
            {
                // Presence gate first. This runs from a module tick, after the chainloader finished, so the live plugin
                // table is complete.
                if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out PluginInfo plugin))
                {
                    Disable($"{NotSubscribed}BloodVFX ({PluginGuid}) is not installed");
                    return;
                }
                _bloodVfxVersion = plugin?.Metadata?.Version?.ToString() ?? "unknown";

                // Scoped to the one assembly that can own the type, never a global type scan.
                Type type = null;
                bool assemblyLoaded = false;
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length && type == null; i++)
                {
                    if (!string.Equals(assemblies[i].GetName().Name, AssemblyName, StringComparison.Ordinal))
                        continue;
                    assemblyLoaded = true;
                    type = assemblies[i].GetType(TypeName, false);
                }
                if (type == null)
                {
                    Disable($"{NotSubscribed}type {TypeName} not found in assembly {AssemblyName}"
                        + (assemblyLoaded ? string.Empty : " (assembly not loaded)"));
                    return;
                }

                var binding = new VisorBloodSplashBinding(type, OnGore);
                if (binding.Kind == VisorBloodSplashBindingKind.None)
                {
                    Disable($"{NotSubscribed}{TypeName} has no complete SubscribeWithTint/UnsubscribeWithTint, "
                        + "SubscribeWithGibFlag/UnsubscribeWithGibFlag or Subscribe/Unsubscribe pair taking the expected listener");
                    return;
                }
                _binding = binding;
            }
            catch (Exception e)
            {
                Disable($"{NotSubscribed}binding threw ({e.GetType().Name}: {e.Message})");
            }
        }

        // Drops the binding for the session (never retried) and warns why, once.
        private static void Disable(string why)
        {
            _binding = null;
            _subscribed = false;
            if (_reported)
                return;

            _reported = true;
            UiPlugin.Log?.LogWarning($"[VisorBloodSplash] {why}; Visor Blood Splash does nothing.");
        }

        // Runs inside BloodVFX's burst, on the main thread, once per burst, and never throws back into it. It allocates
        // nothing except the debug line a landed splash formats (at most 3 a second, past the rate gate). The tint is the
        // creature blood tint the burst is drawn with; an alpha of 0 or less (every burst from an older pair) is the
        // authored red, and the stage reads it so.
        private static void OnGore(Vector3 origin, Vector3 direction, float weight, bool isGib, Color tint)
        {
            if (!_subscribed || !VisorBloodSettings.Enabled || !VisorBloodSplashSettings.Enabled)
                return;

            try
            {
                GameNetworkManager network = GameNetworkManager.Instance;
                PlayerControllerB local = network != null ? network.localPlayerController : null;
                if (local == null || local.isPlayerDead || !local.isPlayerControlled)
                    return;

                // The camera the visor post-process draws on (VisorPostFxHost targets the local gameplay camera).
                Camera camera = local.gameplayCamera;
                if (camera == null)
                    return;

                Vector3 viewport = camera.WorldToViewportPoint(origin);
                VisorBloodSplash splash = VisorBloodSplashModel.Evaluate(camera.transform.position, local.transform.position, viewport, origin, direction, weight, isGib);
                if (!splash.Hit || !Gate.TryAccept(Time.unscaledTime))
                    return;

                // #1789 (W5-B): the spray's unit direction in camera space turns a directional splat along its travel across the view.
                bool hasDirection = direction.sqrMagnitude > VisorBloodSplashModel.DirectionEpsilonSqr;
                Vector3 cameraDirection = hasDirection ? camera.transform.InverseTransformDirection(direction.normalized) : Vector3.zero;
                VisorBloodStage.SplashAt(splash.Viewport, splash.Distance, isGib, hasDirection, cameraDirection.x, cameraDirection.y, tint);
                UiPlugin.Log?.LogDebug(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[VisorBloodSplash] splash gib={0} distance={1:0.00}m weight={2:0.00} direction={3} camDir=({4:0.00},{5:0.00}) tint=({6:0.00},{7:0.00},{8:0.00},{9:0.00})",
                    isGib, splash.Distance, weight, hasDirection, cameraDirection.x, cameraDirection.y, tint.r, tint.g, tint.b, tint.a));
            }
            catch (Exception e)
            {
                if (_goreWarned)
                    return;

                _goreWarned = true;
                UiPlugin.Log?.LogWarning($"[VisorBloodSplash] Visor Blood Splash skipped a gore burst ({e.GetType().Name}: {e.Message}).");
            }
        }
    }
}
