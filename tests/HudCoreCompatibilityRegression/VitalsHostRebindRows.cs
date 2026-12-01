using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZUI;
using Object = UnityEngine.Object;
using Step = Y4NGZUI.VitalsHostRebind.Step;

// #1882 (C4): the Vitals driver follows a replaced HUD host and never answers a stale HUDManager. GameplayHudHost,
// NativePlayerHudController and the HUDManager.Start postfix that calls its Ensure are plugin-only. Here each host is a
// stand-in component on its own root (GameplayHudHost is a component on the root GameplayHudHost.Ensure builds, and goes
// with that root's Destroy), each manager a stub HUDManager and each controller a stand-in in its host's tree. The decision
// is the real one, VitalsHostRebind.Decide, applied as NativePlayerHudController.Ensure applies it after
// GameplayHudHost.Ensure and the Vitals ownership gate: Replace stands the live controller down (the slot cleared, disabled,
// its Destroy deferred) and builds one under the current host, Build builds one, Skip and Keep do nothing. Each message
// starts with its row id.
internal static class VitalsHostRebindRows
{
    internal static void Run(Action<bool, string> check)
    {
        HelperReplacesAnotherOrDestroyedHost(check);
        DuplicateManagerRebindsUnderTheNewHost(check);
        StaleManagerNeverStandsDownOrBuilds(check);
        TeardownWritesOnlyItsOwnHostsLayer(check);
    }

    // C4-HOST2: replace for another host, live, with its Destroy pending, or destroyed (DestroyImmediate, or Destroy once the
    // frame ends), and keep for the same live host; a destroyed host is replaced by Unity's null rule, not reference identity.
    // Without a live current host nothing is rebound.
    private static void HelperReplacesAnotherOrDestroyedHost(Action<bool, string> check)
    {
        var hud = new HUDManager();
        Host current = NewHost("CurrentHost");
        Host other = NewHost("OtherHost");
        var controller = new GameObject("Y4NGZ_NativePlayerHudController");

        check(!VitalsHostRebind.HostReplaced(current, current)
                && VitalsHostRebind.Decide(hud, hud, current, controller, current) == Step.Keep,
            "C4-HOST2: a controller under the current live host must be kept.");
        check(VitalsHostRebind.HostReplaced(other, current)
                && VitalsHostRebind.Decide(hud, hud, current, controller, other) == Step.Replace,
            "C4-HOST2: a controller under another live host must be replaced.");

        Host pending = NewHost("PendingHost");
        Object.Destroy(pending.gameObject);
        check(pending != null && VitalsHostRebind.HostReplaced(pending, current)
                && VitalsHostRebind.Decide(hud, hud, current, controller, pending) == Step.Replace,
            "C4-HOST2: a controller under a host whose Destroy is still pending must be replaced in that frame.");
        Object.EndFrame();
        check(pending == null && VitalsHostRebind.HostReplaced(pending, current)
                && VitalsHostRebind.Decide(hud, hud, current, controller, pending) == Step.Replace,
            "C4-HOST2: a controller under a host destroyed at the frame's end must be replaced.");

        Host immediate = NewHost("ImmediateHost");
        Object.DestroyImmediate(immediate.gameObject);
        check(immediate == null && VitalsHostRebind.HostReplaced(immediate, current)
                && VitalsHostRebind.Decide(hud, hud, current, controller, immediate) == Step.Replace,
            "C4-HOST2: a controller under a host destroyed with DestroyImmediate must be replaced.");
        check(VitalsHostRebind.HostReplaced(immediate, immediate),
            "C4-HOST2: a destroyed host must count as replaced even against its own reference (Unity null, not identity).");

        check(VitalsHostRebind.Decide(hud, hud, null, controller, other) == Step.Skip
                && VitalsHostRebind.Decide(hud, hud, immediate, controller, other) == Step.Skip,
            "C4-HOST2: without a live current host the controller must be neither stood down nor rebuilt.");

        Object.DestroyImmediate(current.gameObject);
        Object.DestroyImmediate(other.gameObject);
        Object.DestroyImmediate(controller);
    }

    // C4-HOST2: a duplicate HUDManager. The old manager's controller lives under the old host. The new manager's Awake makes
    // it HUDManager.Instance and defers the old manager's Destroy; its Start's GameplayHudHost.Ensure builds the new host and
    // defers the old host's. Ensure stands the old controller down and builds one under the new host: exactly one drives,
    // in that frame and after it, and a later Ensure for the same host keeps it.
    private static void DuplicateManagerRebindsUnderTheNewHost(Action<bool, string> check)
    {
        var vitals = new VitalsModel();
        var oldHud = new HUDManager();
        Host oldHost = NewHost("OldHost");
        check(vitals.Ensure(oldHud, oldHud, oldHost) == Step.Build && vitals.Live != null && vitals.Live.Host == oldHost,
            "C4-HOST2: the first HUD start must build the controller under its host.");
        Controller old = vitals.Live;

        var newHud = new HUDManager();
        Object.Destroy(oldHud);
        Host newHost = NewHost("NewHost");
        Object.Destroy(oldHost.gameObject);
        Step step = vitals.Ensure(newHud, newHud, newHost);
        Controller rebuilt = vitals.Live;
        check(step == Step.Replace && old != null && old.StoodDown && !old.enabled
                && rebuilt != null && !ReferenceEquals(rebuilt, old) && rebuilt.Host == newHost
                && rebuilt.transform.parent == newHost.transform && vitals.Driving() == 1,
            "C4-HOST2: the new HUD start must stand the old controller down and build one under the new host in that frame.");

        Object.EndFrame();
        check(old == null && oldHost == null && vitals.Live == rebuilt && rebuilt != null && rebuilt.enabled
                && vitals.Driving() == 1,
            "C4-HOST2: after the frame's end the old controller must be gone and only the new host's one drives.");
        check(vitals.Ensure(newHud, newHud, newHost) == Step.Keep && vitals.Live == rebuilt
                && vitals.Builds == 2 && vitals.StandDowns == 1,
            "C4-HOST2: a later Ensure for the same host must keep the rebuilt controller.");

        Object.DestroyImmediate(newHost.gameObject);
        Object.DestroyImmediate(newHud);
    }

    // C4-HOST3: a stale HUDManager (not HUDManager.Instance, which is set) never stands the controller down and never builds a
    // second one, whatever host GameplayHudHost.Ensure gave it, whether a controller lives, and while its own Destroy is
    // pending or landed. With no live Instance (unset or destroyed) the gate is open, as before C4.
    private static void StaleManagerNeverStandsDownOrBuilds(Action<bool, string> check)
    {
        var vitals = new VitalsModel();
        var currentHud = new HUDManager();
        var staleHud = new HUDManager();
        Host currentHost = NewHost("CurrentHost");
        // The host GameplayHudHost.Ensure gives the stale manager: one on its own canvas.
        Host staleHost = NewHost("StaleHost");

        check(vitals.Ensure(staleHud, currentHud, staleHost) == Step.Skip && vitals.Live == null && vitals.Builds == 0,
            "C4-HOST3: a stale manager must not build a controller while none lives.");
        check(vitals.Ensure(currentHud, currentHud, currentHost) == Step.Build && vitals.Driving() == 1,
            "C4-HOST3: the current manager must build the controller.");
        Controller live = vitals.Live;

        check(vitals.Ensure(staleHud, currentHud, staleHost) == Step.Skip && OnlyLive(vitals, live),
            "C4-HOST3: a stale manager's other host must not stand the controller down or build a second one.");
        check(vitals.Ensure(staleHud, currentHud, currentHost) == Step.Skip && OnlyLive(vitals, live),
            "C4-HOST3: a stale manager given the current host must leave the controller as it is.");

        Object.Destroy(staleHud);
        check(vitals.Ensure(staleHud, currentHud, staleHost) == Step.Skip && OnlyLive(vitals, live),
            "C4-HOST3: a stale manager whose Destroy is pending must not stand the controller down or build a second one.");
        Object.EndFrame();
        check(staleHud == null && vitals.Ensure(staleHud, currentHud, staleHost) == Step.Skip && OnlyLive(vitals, live),
            "C4-HOST3: a destroyed stale manager must not stand the controller down or build a second one.");

        Host goneHost = NewHost("GoneHost");
        Object.DestroyImmediate(goneHost.gameObject);
        check(VitalsHostRebind.Decide(staleHud, currentHud, staleHost, live, goneHost) == Step.Skip,
            "C4-HOST3: a stale manager must not rebind a controller even when that controller's host is gone.");

        var lone = new HUDManager();
        var goneInstance = new HUDManager();
        Object.DestroyImmediate(goneInstance);
        check(VitalsHostRebind.IsCurrentManager(lone, null) && VitalsHostRebind.IsCurrentManager(lone, goneInstance)
                && VitalsHostRebind.Decide(lone, null, currentHost, null, null) == Step.Build
                && VitalsHostRebind.Decide(lone, goneInstance, currentHost, null, null) == Step.Build,
            "C4-HOST3: with no live HUDManager.Instance any manager must still build the controller, as before.");
        check(!VitalsHostRebind.IsCurrentManager(lone, currentHud),
            "C4-HOST3: a manager other than a live HUDManager.Instance must not count as current.");

        Object.DestroyImmediate(currentHost.gameObject);
        Object.DestroyImmediate(staleHost.gameObject);
        Object.DestroyImmediate(currentHud);
        Object.DestroyImmediate(lone);
    }

    // C4-HOST4: the stand-down's layer writes (ResetPrefabFade: HudOpacity.EndCarrying and the Vitals prefab layer back to
    // 1) go through GameplayHudHost's statics, which resolve the current host. A controller stood down by Replace, after
    // the new host became current and while its own host's Destroy is pending, writes nothing there; one stood down on
    // Vitals ownership loss under the current host writes as before C4.
    private static void TeardownWritesOnlyItsOwnHostsLayer(Action<bool, string> check)
    {
        var vitals = new VitalsModel();
        var oldHud = new HUDManager();
        Host oldHost = NewHost("OldHost");
        vitals.Ensure(oldHud, oldHud, oldHost);
        Controller old = vitals.Live;

        var newHud = new HUDManager();
        Object.Destroy(oldHud);
        Host newHost = NewHost("NewHost");
        Object.Destroy(oldHost.gameObject);
        check(vitals.Ensure(newHud, newHud, newHost) == Step.Replace && old != null && old.StoodDown && !old.WroteLayer,
            "C4-HOST4: a controller stood down by Replace must not write the new host's Vitals layer.");
        Controller rebuilt = vitals.Live;

        Object.EndFrame();
        vitals.LoseOwnership();
        check(rebuilt != null && rebuilt.StoodDown && rebuilt.WroteLayer && vitals.Live == null,
            "C4-HOST4: a controller stood down on Vitals ownership loss under the current host must still write its layer.");

        Object.EndFrame();
        Object.DestroyImmediate(newHost.gameObject);
        Object.DestroyImmediate(newHud);
    }

    // The one controller still drives, nothing was stood down and no second one was built.
    private static bool OnlyLive(VitalsModel vitals, Controller live) =>
        vitals.Live == live && live != null && live.enabled && !live.StoodDown
        && vitals.Driving() == 1 && vitals.Builds == 1 && vitals.StandDowns == 0;

    private static Host NewHost(string name) => new GameObject(name).AddComponent<Host>();

    // GameplayHudHost's stand-in: a component on its own root.
    private sealed class Host : MonoBehaviour
    {
    }

    // NativePlayerHudController's stand-in: StandDown and OnDestroy as the real ones touch the static slot.
    private sealed class Controller : MonoBehaviour
    {
        internal VitalsModel Model;
        internal Host Host;
        internal bool StoodDown;
        // Whether StandDown's restore wrote the Vitals prefab layer (ResetPrefabFade), through statics that resolve the
        // current host: only while that host is this controller's own.
        internal bool WroteLayer;

        // StandDown: the slot is cleared at once, the stock presentation restored, the component disabled, its Destroy
        // deferred.
        internal void StandDown()
        {
            StoodDown = true;
            if (Model.Live == this)
                Model.Live = null;
            WroteLayer = !VitalsHostRebind.HostReplaced(Host, Model.CurrentHost);
            enabled = false;
            Object.Destroy(gameObject);
        }

        // OnDestroy: the slot is cleared only while it still holds this controller.
        internal override void OnDestroyed()
        {
            base.OnDestroyed();
            if (Model.Live == this)
                Model.Live = null;
        }
    }

    // NativePlayerHudController's static slot and its Ensure after GameplayHudHost.Ensure and the Vitals ownership gate.
    private sealed class VitalsModel
    {
        private readonly List<Controller> _built = new List<Controller>();

        internal Controller Live;
        // GameplayHudHost.Instance: GameplayHudHost.Ensure makes the host it returns current.
        internal Host CurrentHost;
        internal int Builds;
        internal int StandDowns;

        internal Step Ensure(HUDManager hud, HUDManager currentHud, Host host)
        {
            if (host != null)
                CurrentHost = host;
            Controller current = Live;
            Step step = VitalsHostRebind.Decide(hud, currentHud, host, current, current != null ? current.Host : null);
            if (step == Step.Skip || step == Step.Keep)
                return step;
            if (step == Step.Replace)
            {
                StandDowns++;
                current.StandDown();
            }

            var go = new GameObject("Y4NGZ_NativePlayerHudController");
            go.transform.SetParent(host.transform, false);
            Controller built = go.AddComponent<Controller>();
            built.Model = this;
            built.Host = host;
            _built.Add(built);
            Builds++;
            Live = built;
            return step;
        }

        // OnOwnershipChanged on Vitals lost: the live controller stands down.
        internal void LoseOwnership()
        {
            if (Live != null)
                Live.StandDown();
        }

        // Controllers that still drive: alive and enabled.
        internal int Driving()
        {
            int count = 0;
            foreach (Controller controller in _built)
            {
                if (controller != null && controller.enabled)
                    count++;
            }
            return count;
        }
    }
}
