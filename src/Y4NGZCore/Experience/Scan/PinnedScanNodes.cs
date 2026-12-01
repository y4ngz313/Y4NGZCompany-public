using System;
using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Y4NGZCore;

namespace Y4NGZCompany.Experience.Scan
{
    /// <summary>
    /// Keeps up to <see cref="Capacity"/> scan nodes on the local player's scan HUD for a lifetime, without a scan
    /// ping and regardless of range or line of sight. Main-thread only; local presentation, nothing is networked.
    /// <para>Lifetime: a pin shows until its seconds run out (<see cref="Time.unscaledTime"/>). With
    /// <see cref="Capacity"/> (4) pins held, a new pin drops the oldest-pinned one; re-pinning refreshes a pin.
    /// A pin made with an owner (#1523 K2, <see cref="Pin(ScanNodeProperties, float, object)"/>) never drops or takes over
    /// another owner's pin: a full set only lets it replace the oldest pin of its own owner.</para>
    /// <para>Rendering: each scan pass puts a pin on screen and, while no scan element shows it, assigns it through
    /// vanilla <c>HUDManager.AssignNodeToUIElement</c>, so every scan renderer (stock or a Y4NGZUI theme) draws it
    /// like a scanned node. A pin draws only while its node is in front of the player's gameplay camera; behind it,
    /// the pin keeps its lifetime and slot and shows again once the player faces it.</para>
    /// <para>Every pin clears when the ship leaves (on every peer) and when a scene unloads. If a vanilla member this
    /// needs is missing, one warning is logged and <see cref="Pin"/> returns false.</para>
    /// </summary>
    public static class PinnedScanNodes
    {
        /// <summary>The most nodes pinned at once; a further pin drops the oldest-pinned one.</summary>
        public const int Capacity = ScanNodePinSet<ScanNodeProperties>.DefaultCapacity;

        private const string LogPrefix = "[ScanPins]";

        private static readonly ScanNodePinSet<ScanNodeProperties> Pins = new ScanNodePinSet<ScanNodeProperties>(Capacity);
        private static readonly HudPinHost Host = new HudPinHost();

        private static Harmony _harmony;
        private static bool _enabled;
        private static bool _faultReported;
        private static AccessTools.FieldRef<HUDManager, Dictionary<RectTransform, ScanNodeProperties>> _scanNodes;
        private static AccessTools.FieldRef<HUDManager, List<ScanNodeProperties>> _nodesOnScreen;
        private static Action<HUDManager, ScanNodeProperties> _assignNodeToUIElement;

        /// <summary>
        /// Pins <paramref name="node"/> on the scan HUD for <paramref name="seconds"/>; it appears on the next scan
        /// pass. Re-pinning refreshes the lifetime; a non-positive lifetime unpins. Returns false when the node is
        /// null or destroyed, the lifetime is non-positive, or pins are disabled.
        /// </summary>
        public static bool Pin(ScanNodeProperties node, float seconds)
        {
            if (!_enabled || node == null)
                return false;

            return Pins.Pin(node, Time.unscaledTime, seconds);
        }

        /// <summary>Releases <paramref name="node"/>; the next scan pass drops it unless vanilla still sees it.
        /// Returns false when it was not pinned.</summary>
        public static bool Unpin(ScanNodeProperties node) => Pins.Unpin(node);

        /// <summary>Releases every pin.</summary>
        public static void Clear() => Pins.Clear();

        /// <summary>True while <paramref name="node"/> is pinned and its lifetime has not run out.</summary>
        public static bool IsPinned(ScanNodeProperties node) => node != null && Pins.IsLive(node, Time.unscaledTime);

        /// <summary>
        /// #1523 (K2): pins <paramref name="node"/> for <paramref name="owner"/> for <paramref name="seconds"/>. The same
        /// owner re-pinning refreshes the lifetime. It never evicts or takes over a pin of another owner or an
        /// ownerless pin (<see cref="Pin(ScanNodeProperties, float)"/>): it takes a free slot, else replaces the oldest pin
        /// of its own owner, else returns false. A non-positive lifetime releases the owner's own pin. Returns false
        /// when the node or the owner is null, the node is destroyed, the lifetime is non-positive, or pins are disabled.
        /// </summary>
        public static bool Pin(ScanNodeProperties node, float seconds, object owner)
        {
            if (!_enabled || node == null || owner == null)
                return false;

            return Pins.Pin(node, Time.unscaledTime, seconds, owner);
        }

        /// <summary>#1523 (K2): true while <paramref name="node"/> is pinned by <paramref name="owner"/> and its lifetime has not run out.</summary>
        public static bool IsPinnedBy(ScanNodeProperties node, object owner) =>
            node != null && owner != null && Pins.IsPinnedBy(node, Time.unscaledTime, owner);

        /// <summary>
        /// #1523 (K2): true while <paramref name="node"/> is pinned, its lifetime has not run out, and a scan pass found it
        /// outside vanilla's own on-screen set, so only the pin keeps it on the HUD. Sticky until it is pinned again.
        /// </summary>
        public static bool IsPinOnly(ScanNodeProperties node) => node != null && Pins.IsLive(node, Time.unscaledTime) && Pins.IsPinOnly(node);

        /// <summary>
        /// Resolves the vanilla scan members and patches the scan pass and the ship leave. Idempotent; called from
        /// <see cref="CorePlugin"/> Awake. A missing member or a failed patch logs one warning and leaves pins disabled.
        /// </summary>
        internal static void Install()
        {
            if (_harmony != null)
                return;

            _harmony = new Harmony(CorePlugin.PluginGuid + ".scanpins");
            try
            {
                const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo assignNewNodes = typeof(HUDManager).GetMethod(
                    "AssignNewNodes", Members, null, new[] { typeof(PlayerControllerB) }, null);
                MethodInfo assignNode = typeof(HUDManager).GetMethod(
                    "AssignNodeToUIElement", Members, null, new[] { typeof(ScanNodeProperties) }, null);
                // StartOfRound.ShipLeave runs on every peer: EndGameClientRpc and the gameOverAnimation coroutine
                // (ShipLeaveAutomatically, reached from SetShipToLeaveOnMidnightClientRpc and the all-dead paths) call it.
                MethodInfo shipLeave = typeof(StartOfRound).GetMethod("ShipLeave", Members, null, Type.EmptyTypes, null);
                FieldInfo scanNodes = typeof(HUDManager).GetField("scanNodes", Members);
                FieldInfo nodesOnScreen = typeof(HUDManager).GetField("nodesOnScreen", Members);

                string missing = null;
                if (assignNewNodes == null)
                    missing = AddMissing(missing, "HUDManager.AssignNewNodes(PlayerControllerB)");
                if (assignNode == null || assignNode.ReturnType != typeof(void))
                    missing = AddMissing(missing, "HUDManager.AssignNodeToUIElement(ScanNodeProperties)");
                if (shipLeave == null)
                    missing = AddMissing(missing, "StartOfRound.ShipLeave()");
                if (scanNodes == null || scanNodes.FieldType != typeof(Dictionary<RectTransform, ScanNodeProperties>))
                    missing = AddMissing(missing, "HUDManager.scanNodes");
                if (nodesOnScreen == null || nodesOnScreen.FieldType != typeof(List<ScanNodeProperties>))
                    missing = AddMissing(missing, "HUDManager.nodesOnScreen");
                if (missing != null)
                {
                    CorePlugin.Log?.LogWarning($"{LogPrefix} Vanilla scan members not found ({missing}); scan-node pins are disabled.");
                    return;
                }

                _scanNodes = AccessTools.FieldRefAccess<HUDManager, Dictionary<RectTransform, ScanNodeProperties>>(scanNodes);
                _nodesOnScreen = AccessTools.FieldRefAccess<HUDManager, List<ScanNodeProperties>>(nodesOnScreen);
                _assignNodeToUIElement = AccessTools.MethodDelegate<Action<HUDManager, ScanNodeProperties>>(assignNode);

                _harmony.Patch(shipLeave, postfix: new HarmonyMethod(
                    AccessTools.Method(typeof(PinnedScanNodes), nameof(ShipLeavePostfix))));
                // Last, so pins are re-added after every other postfix has settled this pass's visible set; the
                // element loop that drops nodes missing from it runs after AssignNewNodes returns.
                _harmony.Patch(assignNewNodes, postfix: new HarmonyMethod(
                    AccessTools.Method(typeof(PinnedScanNodes), nameof(AssignNewNodesPostfix))) { priority = Priority.Last });
                SceneManager.sceneUnloaded += OnSceneUnloaded;
                _enabled = true;
                CorePlugin.Log?.LogInfo($"{LogPrefix} Scan-node pins active.");
            }
            catch (Exception e)
            {
                CorePlugin.Log?.LogWarning($"{LogPrefix} Scan-node pins could not be installed ({e.GetType().Name}: {e.Message}); scan-node pins are disabled.");
            }
        }

        private static string AddMissing(string list, string member) => list == null ? member : list + ", " + member;

        private static void AssignNewNodesPostfix(HUDManager __instance, PlayerControllerB playerScript)
        {
            if (Pins.Count == 0)
                return;

            try
            {
                Host.Hud = __instance;
                // The camera vanilla's element loop projects with (UpdateScanNodes).
                Host.Camera = playerScript != null ? playerScript.gameplayCamera : null;
                Pins.Reassert(Time.unscaledTime, Host);
            }
            catch (Exception e)
            {
                if (!_faultReported)
                {
                    _faultReported = true;
                    CorePlugin.Log?.LogWarning($"{LogPrefix} Re-asserting pinned scan nodes failed; vanilla scanning continues. {e}");
                }
            }
            finally
            {
                Host.Hud = null;
                Host.Camera = null;
            }
        }

        private static void ShipLeavePostfix() => Pins.Clear();

        private static void OnSceneUnloaded(Scene scene) => Pins.Clear();

        /// <summary>The live HUD for one <see cref="ScanNodePinSet{T}.Reassert"/> call, read through the cached accessors.</summary>
        private sealed class HudPinHost : IScanNodePinHost<ScanNodeProperties>
        {
            internal HUDManager Hud;
            internal Camera Camera;

            public bool IsAlive(ScanNodeProperties node) => node != null;

            // Vanilla hides an element only for viewport x/y outside [0, 1]; behind the camera (z <= 0) the x/y are
            // mirrored into that range, so a pin there would be drawn at the wrong spot.
            public bool InView(ScanNodeProperties node) =>
                Camera != null && Camera.WorldToViewportPoint(node.transform.position).z > 0f;

            public bool IsOnScreen(ScanNodeProperties node) => _nodesOnScreen(Hud).Contains(node);

            public void AddOnScreen(ScanNodeProperties node) => _nodesOnScreen(Hud).Add(node);

            public bool IsAssigned(ScanNodeProperties node) => _scanNodes(Hud).ContainsValue(node);

            public void Assign(ScanNodeProperties node) => _assignNodeToUIElement(Hud, node);
        }
    }
}
