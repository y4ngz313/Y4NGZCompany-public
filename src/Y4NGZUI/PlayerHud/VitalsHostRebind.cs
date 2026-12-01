using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (C4): whether <see cref="NativePlayerHudController.Ensure"/> builds, keeps or rebinds the Vitals driver. A
    /// duplicate HUDManager's Awake only defers the old manager's Destroy, so the new Start may build a new
    /// <see cref="GameplayHudHost"/> while the controller under the old host still lives: that controller stands down and a
    /// new one is built under the new host. Only HUDManager.Instance does either; a stale manager neither stands the
    /// controller down nor builds a second one. Engine-light (Unity's null rules only), so the HUD Core harness runs the
    /// decision Ensure takes, and the own-host check DrivePrefab puts on the instance its mod meters draw on.
    /// </summary>
    internal static class VitalsHostRebind
    {
        internal enum Step
        {
            /// <summary>Nothing: no current host, or a stale manager.</summary>
            Skip,
            /// <summary>The live controller stays: it was built under the current host.</summary>
            Keep,
            /// <summary>No live controller: one is built under the current host.</summary>
            Build,
            /// <summary>The live controller's host was replaced: it stands down and one is built under the current host.</summary>
            Replace,
        }

        /// <summary>
        /// The decision after GameplayHudHost.Ensure(<paramref name="hud"/>) and the Vitals ownership gate.
        /// <paramref name="currentHud"/> is HUDManager.Instance, <paramref name="host"/> what GameplayHudHost.Ensure returned,
        /// <paramref name="controller"/> the live controller, if any, and <paramref name="controllerHost"/> the host it was
        /// built under.
        /// </summary>
        internal static Step Decide(Object hud, Object currentHud, Object host, Object controller, Object controllerHost)
        {
            if (host == null || !IsCurrentManager(hud, currentHud))
                return Step.Skip;
            if (controller == null)
                return Step.Build;
            return HostReplaced(controllerHost, host) ? Step.Replace : Step.Keep;
        }

        /// <summary>
        /// <paramref name="hud"/> is <paramref name="currentHud"/> (HUDManager.Instance), or no live Instance exists, as
        /// before #1882 C4.
        /// </summary>
        internal static bool IsCurrentManager(Object hud, Object currentHud) => currentHud == null || hud == currentHud;

        /// <summary>
        /// The controller's own host is destroyed (Unity null, a Destroy already landed) or is not
        /// <paramref name="currentHost"/>.
        /// </summary>
        internal static bool HostReplaced(Object ownHost, Object currentHost) => ownHost == null || ownHost != currentHost;

        /// <summary>
        /// #1882 (C4): <paramref name="candidate"/>, the current host's newest Vitals prefab instance
        /// (GameplayHudHost.PrefabInstance), when it lies under <paramref name="ownHost"/>, the host the controller was built
        /// under; null otherwise, and while either is gone. A controller draws its mod meters only on its own host's instance,
        /// never on one under a host that replaced its own.
        /// </summary>
        internal static Transform OwnInstance(Transform candidate, Component ownHost) =>
            candidate != null && ownHost != null && candidate.IsChildOf(ownHost.transform) ? candidate : null;
    }
}
