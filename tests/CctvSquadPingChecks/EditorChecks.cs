using System;
using System.IO;
using System.Reflection;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.HighDefinition;
using Unity.Netcode;
using GameNetcodeStuff;
using Y4NGZCompany.Core;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Cameras;
using Y4NGZCompany.ShipSystems.Surveillance;
using Y4NGZCompany.ShipSystems.Rendering.Outlines;
using Y4NGZCompany.ShipSystems.Rendering;
public static class CctvSquadPingChecks {
 static string Arg(string key){var args=Environment.GetCommandLineArgs();return args[Array.IndexOf(args,key)+1];}
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);Debug.Log("PASS "+message);}
 static void Call(object obj,string name)=>obj.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)?.Invoke(obj,null);
    static string Settings(Camera camera)
    {
        var data = camera.GetComponent<HDAdditionalCameraData>();
        string settings = data.customRenderingSettings ? "C" : "c";
        foreach (FrameSettingsField field in Enum.GetValues(typeof(FrameSettingsField)))
        {
            int index = (int)field;
            if (index < 0 || index >= 128) continue;
            settings += (data.renderingPathCustomFrameSettings.IsEnabled(field) ? "1" : "0") +
                (data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)index] ? "m" : "-");
        }
        return settings;
    }

    static bool Bit(Camera camera, FrameSettingsField field, out bool mask)
    {
        var data = camera.GetComponent<HDAdditionalCameraData>();
        mask = data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field];
        return data.renderingPathCustomFrameSettings.IsEnabled(field);
    }

    static System.Collections.Generic.Dictionary<FrameSettingsField, string> FieldSnapshot(Camera camera)
    {
        var result = new System.Collections.Generic.Dictionary<FrameSettingsField, string>();
        foreach (FrameSettingsField field in Enum.GetValues(typeof(FrameSettingsField)))
        {
            int index = (int)field;
            if (index < 0 || index >= 128 || result.ContainsKey(field)) continue;
            result[field] = (Bit(camera, field, out bool mask) ? "1" : "0") + (mask ? "m" : "-");
        }
        return result;
    }

    static Camera LeaseCamera(string name)
    {
        var camera = new GameObject(name).AddComponent<Camera>();
        camera.enabled = false;
        var data = camera.gameObject.AddComponent<HDAdditionalCameraData>();
        data.customRenderingSettings = false;
        data.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.CustomPass, false);
        data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass] = false;
        return camera;
    }

    // Counted leases in either disposal order, Feed refusal, and exact baseline restoration.
    static void LeaseChecks()
    {
        foreach (bool reverse in new[] { false, true })
        {
            var camera = LeaseCamera(reverse ? "LeaseReverse" : "LeaseForward");
            string baseline = Settings(camera);
            bool grantedA = CameraRenderProfile.TryAcquireFrameSetting(camera, FrameSettingsField.CustomPass, true, "cctv-outline", out var a);
            bool grantedB = CameraRenderProfile.TryAcquireFrameSetting(camera, FrameSettingsField.CustomPass, true, "objective-hint", out var b);
            Check(grantedA && grantedB && Bit(camera, FrameSettingsField.CustomPass, out bool leasedMask) && leasedMask,
                "overlapping CustomPass leases granted and hold the bit on (" + (reverse ? "reverse" : "forward") + ")");
            Check(!CameraRenderProfile.TryAcquireFrameSetting(camera, FrameSettingsField.CustomPass, false, "opposite", out var c) && c == null,
                "opposite-value lease refused while held");
            var first = reverse ? b : a;
            var second = reverse ? a : b;
            first.Dispose();
            first.Dispose();
            Check(Bit(camera, FrameSettingsField.CustomPass, out bool held) && held,
                "first disposal (twice) keeps the shared bit on while another lease holds it");
            second.Dispose();
            Check(Settings(camera) == baseline && !a.IsActive && !b.IsActive && !a.IsRevoked,
                "last disposal restores the camera's original bit and mask");
        }

        // A stale override mask must not become effective when the first lease enables custom settings.
        var stale = LeaseCamera("LeaseStale");
        var staleData = stale.GetComponent<HDAdditionalCameraData>();
        staleData.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.SSR, false);
        staleData.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.SSR] = true;
        string staleOriginal = Settings(stale);
        Check(CameraRenderProfile.TryAcquireFrameSetting(stale, FrameSettingsField.CustomPass, true, "cctv-outline", out var staleLease) &&
            staleData.customRenderingSettings && FieldSnapshot(stale).All(p => p.Key == FrameSettingsField.CustomPass ? p.Value == "1m" : p.Value.EndsWith("-")),
            "first lease on a custom-off camera turns custom settings on with only its own mask bit");
        staleLease.Dispose();
        Check(Settings(stale) == staleOriginal && !staleData.customRenderingSettings,
            "last release restores custom-off, the bits and the stale mask exactly");

        var feed = LeaseCamera("LeaseFeed");
        string feedBaseline = Settings(feed);
        Check(CameraRenderProfile.TryAcquireFrameSetting(feed, FrameSettingsField.CustomPass, true, "early", out var early),
            "lease granted before the feed profile");
        Check(CameraRenderProfile.ApplyFeedProfile(feed, true, true) && early.IsRevoked &&
            !Bit(feed, FrameSettingsField.CustomPass, out bool feedMask) && feedMask,
            "feed profile revokes an earlier settings lease and strips CustomPass");
        string stripped = Settings(feed);
        Check(!CameraRenderProfile.ApplyProfile(feed, CameraRenderRole.Unlit) &&
            !CameraRenderProfile.ApplyProfile(feed, CameraRenderRole.UiCompositor) &&
            CameraRenderProfile.IsFeed(feed) && Settings(feed) == stripped,
            "a Feed camera cannot be reclassified by ApplyProfile");
        Check(!CameraRenderProfile.TryAcquireFrameSetting(feed, FrameSettingsField.CustomPass, true, "cctv-outline", out var refused) &&
            refused == null && Settings(feed) == stripped,
            "feed refuses settings leases and stays stripped");
        Check(CameraRenderProfile.TryBeginOverlay(feed, "cctv-outline", out var overlay) &&
            Settings(feed) == stripped && CameraRenderProfile.NewestOverlay(feed) == overlay,
            "feed overlay lease writes no frame setting");
        int generation = CameraRenderProfile.OverlayGeneration(feed);
        Check(CameraRenderProfile.Revoke(overlay) && overlay.IsRevoked && !overlay.IsActive && !CameraRenderProfile.Revoke(overlay),
            "guard revocation ends the overlay once");
        Check(!CameraRenderProfile.TryBeginOverlay(feed, "cctv-outline", out var suppressed) &&
            suppressed == null && CameraRenderProfile.OverlayGeneration(feed) == generation,
            "revoked effect stays suppressed on the feed");
        Check(CameraRenderProfile.TryBeginOverlay(feed, "objective-hint", out var otherOverlay), "suppression is per effect");
        otherOverlay.Dispose();
        CameraRenderProfile.ReleaseProfile(feed);
        Check(Settings(feed) == feedBaseline, "releasing a converted Feed restores the pre-lease camera baseline exactly");
        bool reboundGranted = CameraRenderProfile.TryBeginOverlay(feed, "cctv-outline", out var rebound);
        Check(!CameraRenderProfile.IsFeed(feed) && reboundGranted, "releasing the feed profile clears the suppression");
        rebound.Dispose();

        var ui = LeaseCamera("LeaseUnlit");
        var unlitFields = new[] { FrameSettingsField.Postprocess, FrameSettingsField.CustomPostProcess,
            FrameSettingsField.AfterPostprocess, FrameSettingsField.ExposureControl, FrameSettingsField.Volumetrics };
        var uiData = ui.GetComponent<HDAdditionalCameraData>();
        foreach (var field in unlitFields)
        {
            uiData.renderingPathCustomFrameSettings.SetEnabled(field, true);
            uiData.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = false;
        }
        string uiBaseline = Settings(ui);
        var before = FieldSnapshot(ui);
        Check(CameraRenderProfile.ApplyProfile(ui, CameraRenderRole.Unlit) && uiData.customRenderingSettings &&
            unlitFields.All(f => !Bit(ui, f, out bool mask) && mask), "Unlit profile disables its five fields");
        var afterUnlit = FieldSnapshot(ui);
        Check(before.Keys.Where(f => !unlitFields.Contains(f)).All(f => before[f][0] == afterUnlit[f][0] && afterUnlit[f][1] == '-'),
            "Unlit profile changes no other field's value and overrides no other field");
        string unlit = Settings(ui);
        Check(CameraRenderProfile.TryAcquireFrameSetting(ui, FrameSettingsField.ExposureControl, true, "fixture-exposure", out var exposure) &&
            Bit(ui, FrameSettingsField.ExposureControl, out _), "lease on an Unlit field wins while held");
        Check(CameraRenderProfile.TryAcquireFrameSetting(ui, FrameSettingsField.CustomPass, true, "objective-hint", out var hint) &&
            Bit(ui, FrameSettingsField.CustomPass, out _), "CustomPass lease granted on an Unlit camera");
        exposure.Dispose();
        hint.Dispose();
        Check(Settings(ui) == unlit, "Unlit profile preserved after its leases end");
        CameraRenderProfile.ReleaseProfile(ui);
        Check(Settings(ui) == uiBaseline && !uiData.customRenderingSettings, "releasing the Unlit profile restores the original settings");
        foreach (string name in new[] { "LeaseForward", "LeaseReverse", "LeaseStale", "LeaseFeed", "LeaseUnlit" })
            UnityEngine.Object.DestroyImmediate(GameObject.Find(name));
    }

    // This unit has no render pipeline, so Core's halo never composites here (the HDRP native unit renders
    // it). These checks read what decides the draw instead: the private HasActiveOutlines and BandAlphas, the
    // registry and the shared marker set, each by name, and a renamed member fails the run.
    // Band alphas per docs/CCTV_OPERATIONS.md "Outline effect": near 0.45, far 0.18, hidden-part factor 0.40.
    static readonly Vector4 HaloAlphas = new Vector4(0.45f, 0.18f, 0.40f, 0f);
    static readonly Type HaloDriver = typeof(CctvOutlineEffectBridge).GetNestedType("CctvOutlineTarget", BindingFlags.NonPublic);

    static FieldInfo Member(Type type, string name) =>
        type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance) ?? throw new MissingFieldException(type.Name, name);
    static object Field(object obj, string name) => Member(obj.GetType(), name).GetValue(obj);
    static void SetField(object obj, string name, object value) => Member(obj.GetType(), name).SetValue(obj, value);
    static object Invoke(object obj, string name) =>
        (obj.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance) ?? throw new MissingMethodException(obj.GetType().Name, name)).Invoke(obj, null);
    static bool WouldDraw(OutlineEffect effect) => (bool)Invoke(effect, "HasActiveOutlines");
    static Vector4 BandAlphas(OutlineEffect effect) => (Vector4)Invoke(effect, "BandAlphas");
    static OutlineTargetSet<Renderer> Registry(OutlineEffect effect) => (OutlineTargetSet<Renderer>)Field(effect, "_targets");
    static LinkedSet<Outline> Markers(OutlineEffect effect) => (LinkedSet<Outline>)Field(effect, "_outlines");
    static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.002f;
    static bool IsColor(System.Collections.Generic.IReadOnlyList<byte> color, byte r, byte g, byte b) => color[0] == r && color[1] == g && color[2] == b;

    // One frame of a ping halo's envelope: the halo appeared shownAgo seconds ago and its hold ends in holdLeft
    // seconds (negative: it ended that long ago). Time.unscaledTime does not advance inside one executeMethod
    // call, so the driver's fields move instead of the clock.
    static void HaloFrame(Component driver, float shownAgo, float holdLeft)
    {
        float now = Time.unscaledTime;
        SetField(driver, "_shownAt", now - shownAgo);
        SetField(driver, "_holdUntil", now + holdLeft);
        Invoke(driver, "Update");
    }

    // Moves every live request's end to now, as if all of them ran out this frame.
    static void ExpireRequestsNow(Component driver)
    {
        var requests = (System.Collections.IDictionary)Field(driver, "_requests");
        foreach (object source in requests.Keys.Cast<object>().ToArray())
        {
            object request = requests[source];
            Member(request.GetType(), "ExpiresAt").SetValue(request, Time.unscaledTime);
            requests[source] = request;
        }
    }

    // Whether the bridge's ShownSquadTargets or ShownCctvTargets set holds the driver.
    static bool InShownSet(string set, Component driver)
    {
        FieldInfo field = typeof(CctvOutlineEffectBridge).GetField(set, BindingFlags.NonPublic | BindingFlags.Static) ??
            throw new MissingFieldException(nameof(CctvOutlineEffectBridge), set);
        return ((System.Collections.IEnumerable)field.GetValue(null)).Cast<object>().Contains(driver);
    }

    // #1741 X5: the entrance beacon draws on its own registry-only effect under the gameplay camera. It draws the squad
    // ping's halo on the Player channel (blue), at the same width and strength, with no pop-in or fade.
    static void BeaconChecks(Camera camera)
    {
        var root = new GameObject("X5BeaconEntrance");
        root.transform.position = camera.transform.position + Vector3.forward * 6 + Vector3.left * 3;
        var lit = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lit.transform.SetParent(root.transform, false);
        var trigger = GameObject.CreatePrimitive(PrimitiveType.Cube);
        trigger.transform.SetParent(root.transform, false);
        trigger.GetComponent<Renderer>().enabled = false;
        var roots = new System.Collections.Generic.List<GameObject> { root, null };

        CctvOutlineEffectBridge.PrepareSquadCamera(camera);
        var squad = camera.GetComponent<OutlineEffect>();
        int outlined = CctvOutlineEffectBridge.ShowBeacon(camera, roots, 3f);
        var beacons = camera.GetComponentsInChildren<OutlineEffect>(true).Where(e => e != squad).ToArray();
        Check(outlined == 1 && beacons.Length == 1, "X5 beacon: ShowBeacon outlines the one entrance root on one beacon effect beside the squad effect");
        var beacon = beacons[0];
        var host = beacon.GetComponent<Camera>();
        Check(beacon.transform.parent == camera.transform && host != null && !host.enabled && host.cullingMask == 0,
            "X5 beacon: effect is hosted on a child of the gameplay camera whose own camera never renders");
        Check(beacon.enabled && beacon.sourceCamera == camera && !beacon.DrawsSharedOutlines && beacon.DrawsDisabledTargets && beacon.LeaseName == "cctv-outline",
            "X5 beacon: effect draws its own registry on the gameplay camera under the cctv-outline lease");
        var disabledOnly = new GameObject("X5BeaconDisabledOnly");
        disabledOnly.transform.position = camera.transform.position + Vector3.forward * 6;
        var disabledCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        disabledCube.transform.SetParent(disabledOnly.transform, false);
        disabledCube.GetComponent<Renderer>().enabled = false;
        Check(CctvOutlineEffectBridge.ShowBeacon(camera, new System.Collections.Generic.List<GameObject> { disabledOnly }, 3f) == 1 &&
            Registry(beacon).Count == 1 && Registry(beacon)[0].Target == disabledCube.GetComponent<Renderer>() &&
            Registry(beacon)[0].Channel == (int)CctvOutlineChannel.Player && WouldDraw(beacon),
            "X5 beacon: the disabled entrance renderer is registered on the Player channel and drawn by the beacon effect");
        Check(squad.TargetCount == 0 && root.GetComponentsInChildren<Outline>(true).Length == 0,
            "X5 beacon: entrance renderers get no squad-ping marker or squad registry entry");
        Check(squad.enabled && squad.HighlightedOnly && BandAlphas(squad) == HaloAlphas,
            "X5 beacon: squad effect draws highlighted markers with the halo's band alphas (0.45, 0.18, hidden 0.40)");
        Check(BandAlphas(beacon) == BandAlphas(squad) && beacon.DepthTestAgainstDisplay == squad.DepthTestAgainstDisplay &&
            IsColor(OutlineHaloStyle.ChannelColor((int)CctvOutlineChannel.Player), 0, 178, 255),
            "X5 beacon: beacon draws the squad ping's halo in blue (0,178,255) with the same band alphas and depth test");

        CctvOutlineEffectBridge.ClearBeacon();
        Check(!beacon.enabled && beacon.TargetCount == 0, "X5 beacon: ClearBeacon empties and disables the beacon effect");
        Check(squad.enabled && squad.HighlightedOnly && BandAlphas(squad) == HaloAlphas,
            "X5 beacon: ClearBeacon leaves the squad effect on and unchanged");
        Check(CctvOutlineEffectBridge.ShowBeacon(camera, roots, 3f) == 1 && beacon.enabled && beacon.TargetCount == 2 &&
            camera.GetComponentsInChildren<OutlineEffect>(true).Count(e => e != squad) == 1,
            "X5 beacon: a second ShowBeacon reuses the one beacon host");

        var other = new GameObject("X5BeaconOtherEye").AddComponent<Camera>();
        other.enabled = false;
        Check(CctvOutlineEffectBridge.ShowBeacon(other, roots, 3f) == 1 && !beacon.enabled && beacon.TargetCount == 0,
            "X5 beacon: moving the beacon to another camera clears the previous camera's beacon");
        Check(CctvOutlineEffectBridge.ShowBeacon(camera, roots, 3f) == 1 && beacon.enabled &&
            camera.GetComponentsInChildren<OutlineEffect>(true).Count(e => e != squad) == 1,
            "X5 beacon: returning to the gameplay camera reuses its existing beacon host");
        CctvOutlineEffectBridge.ClearBeacon();
        CctvOutlineEffectBridge.ClearSquadCameras();
        UnityEngine.Object.DestroyImmediate(other.gameObject);
        UnityEngine.Object.DestroyImmediate(root);
        UnityEngine.Object.DestroyImmediate(disabledOnly);

        var coreHost = new GameObject("X5BeaconCoreDefault");
        var fresh = coreHost.AddComponent<OutlineEffect>();
        fresh.DrawsSharedOutlines = false;
        fresh.sourceCamera = camera;
        var off = GameObject.CreatePrimitive(PrimitiveType.Cube);
        off.transform.position = camera.transform.position + Vector3.forward * 6;
        off.GetComponent<Renderer>().enabled = false;
        fresh.SetTarget(off.GetComponent<Renderer>(), 2);
        Check(!fresh.DrawsDisabledTargets && fresh.TargetCount == 1 && !WouldDraw(fresh),
            "X5 beacon: by default a disabled registry target stays out of the mask");
        fresh.DrawsDisabledTargets = true;
        Check(WouldDraw(fresh), "X5 beacon: DrawsDisabledTargets draws a disabled registry target into the mask");
        UnityEngine.Object.DestroyImmediate(coreHost);
        UnityEngine.Object.DestroyImmediate(off);
    }

    // Shared fades: a request from the other source during a fade resumes from the opacity on screen, the same
    // source moving to another feed starts over, the feed going off leaves a fade a squad ping shares running, and
    // an inactive root is never shown. Starts and ends with the target's halo removed.
    static void SharedHaloChecks(Camera camera, GameObject target, Behaviour driver, Outline marker, OutlineEffect squadEffect)
    {
        Check(OutlineRuntimeAssets.HasShaders(), "the halo bundle the runner passes loads both halo shaders, which CCTV requests need");
        var feedA = new GameObject("SharedFeedA").AddComponent<Camera>(); feedA.enabled = false;
        var feedB = new GameObject("SharedFeedB").AddComponent<Camera>(); feedB.enabled = false;

        Check(CctvOutlineEffectBridge.Show(feedA, target, CctvOutlineChannel.Hostile, 4f) && marker.enabled && Near(marker.opacity, 0f),
            "a CCTV request pops the halo in on feed A");
        HaloFrame(driver, 0.45f, 3f);
        CctvOutlineEffectBridge.Clear(target);
        HaloFrame(driver, 1.1167f, -0.1167f);
        Check(Near(marker.opacity, 0.3f), "the cleared CCTV halo fades on feed A");
        Check(CctvOutlineEffectBridge.ShowSquadPing(camera, target, CctvOutlineChannel.Hostile, 4f) && marker.enabled && marker.Highlighted &&
            Near(marker.opacity, 0.3f) && Near(Time.unscaledTime - (float)Field(driver, "_shownAt"), OutlineHaloStyle.InversePopIn(marker.opacity)),
            "a squad ping on the gameplay camera during a CCTV fade resumes from the opacity on screen, _shownAt = now - InversePopIn(0.3), no drop to 0");
        CctvSquadPing.Clear();
        CctvOutlineEffectBridge.DisableActiveEffectNow();
        Check(!driver.enabled && !marker.enabled, "a reset removes the shared halo");

        Check(CctvOutlineEffectBridge.Show(feedA, target, CctvOutlineChannel.Hostile, 4f), "a CCTV request shows the halo on feed A again");
        HaloFrame(driver, 0.45f, 3f);
        CctvOutlineEffectBridge.Clear(target);
        HaloFrame(driver, 1.1167f, -0.1167f);
        Check(CctvOutlineEffectBridge.Show(feedB, target, CctvOutlineChannel.Hostile, 4f) && marker.enabled && Near(marker.opacity, 0f) &&
            Near((float)Field(driver, "_holdUntil") - (float)Field(driver, "_shownAt"), 4f),
            "a CCTV request on feed B during feed A's CCTV fade removes the halo and pops it in on B from nothing");
        CctvOutlineEffectBridge.DisableActiveEffectNow();
        Check(!driver.enabled && !marker.enabled, "turning the feed off removes a CCTV-only halo at once");

        Check(CctvOutlineEffectBridge.ShowSquadPing(camera, target, CctvOutlineChannel.Hostile, 4f) &&
            CctvOutlineEffectBridge.Show(feedA, target, CctvOutlineChannel.Hostile, 4f) &&
            InShownSet("ShownSquadTargets", driver) && InShownSet("ShownCctvTargets", driver),
            "a squad ping and a CCTV request share one halo");
        float now = Time.unscaledTime;
        SetField(driver, "_shownAt", now - 1f);
        SetField(driver, "_holdUntil", now);
        ExpireRequestsNow(driver);
        Invoke(driver, "Update");
        Check(driver.enabled && Near(marker.opacity, 1f) && InShownSet("ShownSquadTargets", driver) && InShownSet("ShownCctvTargets", driver),
            "both requests run out in the same frame and the shared halo starts to fade");
        CctvOutlineEffectBridge.DisableActiveEffectNow();
        Check(driver.enabled && marker.enabled && !(bool)Field(driver, "_cctv") && !InShownSet("ShownCctvTargets", driver) &&
            InShownSet("ShownSquadTargets", driver) && squadEffect.enabled && WouldDraw(squadEffect),
            "turning the feed off then drops only the CCTV share: the driver stays on and the squad fade goes on");
        CctvOutlineEffectBridge.ClearSquadCameras();
        HaloFrame(driver, 1.1167f, -0.1167f);
        Check(driver.enabled && Near(marker.opacity, 0.3f) && squadEffect.enabled,
            "the squad fade runs on through Update while the released squad effect waits for it");
        HaloFrame(driver, 1.25f, -0.25f);
        Check(!driver.enabled && !marker.enabled && !InShownSet("ShownSquadTargets", driver) && !squadEffect.enabled,
            "the fade ends through Update: the halo goes and the waiting squad effect goes off");

        var inactive = GameObject.CreatePrimitive(PrimitiveType.Cube);
        inactive.name = "InactiveEnemy";
        inactive.AddComponent<EnemyAI>();
        inactive.SetActive(false);
        Check(!CctvOutlineEffectBridge.ShowSquadPing(camera, inactive, CctvOutlineChannel.Hostile, 4f) &&
            !CctvOutlineEffectBridge.Show(feedA, inactive, CctvOutlineChannel.Hostile, 4f) &&
            inactive.GetComponent(HaloDriver) == null && inactive.GetComponentsInChildren<Outline>(true).Length == 0 && !squadEffect.enabled,
            "a squad ping or CCTV request on an inactive root is refused: no halo driver, no marker, no squad effect switched on");

        CctvOutlineEffectBridge.DisableActiveEffectNow();
        UnityEngine.Object.DestroyImmediate(inactive);
        UnityEngine.Object.DestroyImmediate(feedA.gameObject);
        UnityEngine.Object.DestroyImmediate(feedB.gameObject);
    }

    // The slot-0 feed's effect is the CCTV effect and, while a squad ping holds it, a squad effect too. During the ping
    // it draws highlighted (squad-ping) markers only; once the last ping ends, after its fade or at a reset, it draws
    // every marker again and stays on for the CCTV outlines that still hold it. Starts and ends with no halo shown.
    static void HighlightedOnlyResetChecks(Camera camera, Camera feed, GameObject target, Behaviour driver, Outline marker,
        OutlineEffect squadEffect, OutlineEffect feedEffect)
    {
        Check(QuadCameraAssignment.GetBoundCamera(0).Cam == feed && feed.GetComponent<OutlineEffect>() == feedEffect &&
            !feedEffect.HighlightedOnly && !squadEffect.HighlightedOnly,
            "after the earlier pings ended, neither the slot-0 feed effect nor the gameplay effect draws highlighted markers only");
        var feedTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
        feedTarget.name = "FeedOnlyTarget";
        feedTarget.transform.position = feed.transform.position + Vector3.forward * 6 + Vector3.left * 3;
        var feedDriver = (Behaviour)feedTarget.AddComponent(HaloDriver);
        Invoke(feedDriver, "Awake");
        Check(CctvOutlineEffectBridge.Show(feed, feedTarget, CctvOutlineChannel.Player, 4f) && CctvOutlineEffectBridge.ActiveCamera == feed,
            "a CCTV request outlines a target on the slot-0 feed");
        var feedMarker = feedTarget.GetComponent<Outline>();
        Call(feedMarker, "Awake");
        Call(feedMarker, "OnEnable");
        HaloFrame(feedDriver, 0.45f, 3f);
        Check(feedEffect.enabled && !feedMarker.Highlighted && Near(feedMarker.opacity, 1f) && WouldDraw(feedEffect),
            "the slot-0 feed draws its CCTV halo");

        Check(CctvOutlineEffectBridge.ShowSquadPing(camera, target, CctvOutlineChannel.Hostile, 4f), "a squad ping shows the enemy's halo");
        CctvOutlineEffectBridge.PrepareSquadCamera(feed);
        Check(feedEffect.enabled && feedEffect.HighlightedOnly && Near(marker.opacity, 0f) && !WouldDraw(feedEffect),
            "during a squad ping the slot-0 feed effect draws highlighted markers only: the CCTV halo waits while the pinged halo pops in");
        CctvOutlineEffectBridge.ClearSquadPing(target);
        CctvOutlineEffectBridge.ClearSquadCameras();
        Check(feedEffect.HighlightedOnly && squadEffect.enabled, "while the last squad halo fades the squad still holds both effects");
        HaloFrame(driver, 1.25f, -0.25f);
        Check(!marker.enabled && !squadEffect.enabled && !squadEffect.HighlightedOnly &&
            feedEffect.enabled && !feedEffect.HighlightedOnly && WouldDraw(feedEffect),
            "when the last squad halo's fade ends the gameplay effect goes off and the slot-0 feed draws its CCTV halo again");

        Check(CctvOutlineEffectBridge.ShowSquadPing(camera, target, CctvOutlineChannel.Hostile, 4f), "a second squad ping shows the enemy's halo");
        CctvOutlineEffectBridge.PrepareSquadCamera(feed);
        Check(feedEffect.HighlightedOnly && squadEffect.HighlightedOnly, "the second ping holds both effects to highlighted markers");
        CctvSquadPing.Clear();
        Check(!marker.enabled && !driver.enabled && !squadEffect.enabled && !squadEffect.HighlightedOnly &&
            feedEffect.enabled && !feedEffect.HighlightedOnly && WouldDraw(feedEffect),
            "a reset (CctvSquadPing.Clear) ends the ping at once and the slot-0 feed draws its CCTV halo again");

        CctvOutlineEffectBridge.DisableActiveEffectNow();
        Check(!feedEffect.enabled && !feedMarker.enabled && !feedDriver.enabled, "turning the feed off then switches the slot-0 feed effect off");
        UnityEngine.Object.DestroyImmediate(feedTarget);
    }

    // The channel rule (docs/CCTV_OPERATIONS.md "Outline effect"): enemies and traps red, scrap green, players, tools,
    // entrances, doors, terminal objects and everything else blue. The trap fixtures copy the vanilla prefab layouts:
    // the turret's script on TurretScript beside MeshContainer, the landmine's on the child that carries its terminal
    // code, the spike trap's on its kill trigger beside its collider cubes and terminal object, each under its spawned
    // NetworkObject, with the scan node on its own branch.
    static void ChannelRuleChecks()
    {
        const CctvOutlineChannel Red = CctvOutlineChannel.Hostile, Green = CctvOutlineChannel.Item, Blue = CctvOutlineChannel.Player;
        var roots = new System.Collections.Generic.List<GameObject>();
        GameObject Node(string name, GameObject parent)
        {
            var node = new GameObject(name);
            if (parent != null) node.transform.SetParent(parent.transform, false);
            else roots.Add(node);
            return node;
        }
        CctvOutlineChannel Of(GameObject root) => CctvOutlineEffectBridge.ChannelFor(root);

        var turret = Node("ChannelTurretContainer", null);
        turret.AddComponent<NetworkObject>();
        var turretScript = Node("TurretScript", turret);
        turretScript.AddComponent<Turret>();
        turretScript.AddComponent<TerminalAccessibleObject>();
        var mount = Node("Mount", Node("MeshContainer", turret));
        var turretScan = Node("ScanNode", turret);
        Check(Of(turretScript) == Red && Of(mount) == Red && Of(turretScan) == Red,
            "channel rule: a turret's script, its mesh beside the script and its scan node are red");

        var mineRoot = Node("ChannelLandmine", null);
        mineRoot.AddComponent<NetworkObject>();
        var mineBody = Node("Landmine", mineRoot);
        var mine = mineBody.AddComponent<Landmine>();
        mineBody.AddComponent<TerminalAccessibleObject>();
        var mineCollider = Node("GameObject", mineBody);
        var mineScan = Node("ScanNode", mineRoot);
        Check(Of(mineBody) == Red && Of(mineCollider) == Red && Of(mineScan) == Red,
            "channel rule: a live landmine, its collider child and its scan node are red");
        mine.hasExploded = true;
        Check(Of(mineBody) == Blue && Of(mineScan) == Blue, "channel rule: an exploded landmine is no trap and is blue");

        var spikes = Node("ChannelSpikeRoofTrapHazard", null);
        spikes.AddComponent<NetworkObject>();
        var container = Node("Container", spikes);
        Node("Trigger", Node("AnimContainer", container)).AddComponent<SpikeRoofTrap>();
        var spikeCube = Node("Cube", Node("Colliders", container));
        var spikeCode = Node("TerminalObjectContainer", container);
        spikeCode.AddComponent<TerminalAccessibleObject>();
        Check(Of(spikeCube) == Red && Of(spikeCode) == Red, "channel rule: a spike trap's collider cube and terminal object are red");

        var enemy = Node("ChannelEnemy", null);
        enemy.AddComponent<EnemyAI>();
        var crew = Node("ChannelPlayer", null);
        crew.AddComponent<PlayerControllerB>();
        Check(Of(enemy) == Red && Of(Node("Body", enemy)) == Red && Of(crew) == Blue, "channel rule: an enemy and its body are red, a player is blue");

        var scrap = Node("ChannelScrap", null).AddComponent<GrabbableObject>();
        scrap.itemProperties = new Item { isScrap = true };
        var tool = Node("ChannelTool", null).AddComponent<GrabbableObject>();
        tool.itemProperties = new Item { isScrap = false };
        var bare = Node("ChannelBareItem", null).AddComponent<GrabbableObject>();
        Check(Of(scrap.gameObject) == Green && Of(tool.gameObject) == Blue && Of(bare.gameObject) == Blue &&
            CctvOutlineEffectBridge.ItemChannel(scrap) == Green && CctvOutlineEffectBridge.ItemChannel(tool) == Blue,
            "channel rule: scrap is green; a tool, or an item without properties, is blue (the CCTV feed's item halos use the same rule)");

        var door = Node("ChannelDoor", null);
        door.AddComponent<DoorLock>();
        var entrance = Node("ChannelEntrance", null);
        entrance.AddComponent<EntranceTeleport>();
        var bigDoor = Node("ChannelBigDoor", null);
        bigDoor.AddComponent<NetworkObject>();
        var bigDoorCode = Node("Code", bigDoor);
        bigDoorCode.AddComponent<TerminalAccessibleObject>();
        Check(Of(door) == Blue && Of(entrance) == Blue && Of(bigDoorCode) == Blue && Of(Node("ChannelScenery", null)) == Blue && Of(null) == Blue,
            "channel rule: a door, an entrance, a terminal object and plain scenery are blue");

        var building = Node("ChannelBuilding", null);
        building.AddComponent<NetworkObject>();
        var nested = Node("NestedTurretContainer", building);
        nested.AddComponent<NetworkObject>();
        var nestedScript = Node("TurretScript", nested);
        nestedScript.AddComponent<Turret>();
        Check(Of(Node("Wall", building)) == Blue && Of(nestedScript) == Red,
            "channel rule: a turret nested in another spawned object is red, its neighbours in that object stay blue");

        foreach (var root in roots)
            UnityEngine.Object.DestroyImmediate(root);
    }

    // The squad ping's result carries the host's channel, by the same rule, but every receiver draws the channel it reads
    // from the target itself: a result naming another channel (green for a tool, as an earlier host sends) draws blue.
    static void SquadPingChannelChecks(Camera camera)
    {
        var channel = CctvMessageChannel<CctvSquadPingMessage>.Instance;
        var mineRoot = new GameObject("WireLandmine");
        mineRoot.transform.position = camera.transform.position + Vector3.forward * 4;
        var mineOwner = mineRoot.AddComponent<NetworkObject>();
        mineOwner.IsSpawned = true;
        mineOwner.NetworkObjectId = 51;
        NetworkManager.Singleton.SpawnManager.SpawnedObjects[51] = mineOwner;
        var mineBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mineBody.name = "Landmine";
        mineBody.transform.SetParent(mineRoot.transform, false);
        mineBody.AddComponent<Landmine>();
        mineBody.AddComponent<TerminalAccessibleObject>();
        Invoke(mineBody.AddComponent(HaloDriver), "Awake");
        Physics.SyncTransforms();
        int broadcasts = CctvMessageChannel<CctvSquadPingMessage>.Broadcasts;
        channel.SendServer(new CctvSquadPingMessage { CameraIndex = 7, MapSeed = 41, Origin = camera.transform.position, Direction = Vector3.forward });
        var sent = CctvMessageChannel<CctvSquadPingMessage>.LastBroadcast;
        var mineMarker = mineBody.GetComponent<Outline>();
        Check(CctvMessageChannel<CctvSquadPingMessage>.Broadcasts == broadcasts + 1 && sent.Channel == (int)CctvOutlineChannel.Hostile &&
            mineMarker != null && mineMarker.Highlighted && mineMarker.color == (int)CctvOutlineChannel.Hostile,
            "the host sends red for a pinged landmine and its own copy draws the landmine red");
        CctvSquadPing.Clear();

        var tool = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tool.name = "WireTool";
        tool.transform.position = camera.transform.position + Vector3.forward * 6 + Vector3.left * 3;
        tool.AddComponent<GrabbableObject>().itemProperties = new Item { isScrap = false };
        Invoke(tool.AddComponent(HaloDriver), "Awake");
        channel.SendClients(new CctvSquadPingMessage
        {
            Result = true, MapSeed = 41, HasNetworkRoot = false,
            RootPath = CctvPingTargetPath.Capture(tool.transform, null), RootPosition = tool.transform.position,
            Channel = (int)CctvOutlineChannel.Item, ExpiresAt = NetworkManager.Singleton.ServerTime.Time + CctvSquadPing.Lifetime
        });
        var toolMarker = tool.GetComponent<Outline>();
        Check(toolMarker != null && toolMarker.Highlighted && toolMarker.color == (int)CctvOutlineChannel.Player,
            "a result naming green for a tool draws the tool blue: the receiver classifies the target itself");
        CctvSquadPing.Clear();

        NetworkManager.Singleton.SpawnManager.SpawnedObjects.Remove(51);
        UnityEngine.Object.DestroyImmediate(mineRoot);
        UnityEngine.Object.DestroyImmediate(tool);
        Physics.SyncTransforms();
    }
 public static void Run(){
  UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline=null;QualitySettings.renderPipeline=null;
  var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);SceneManager.SetActiveScene(scene);
  AssetBundle.LoadFromFile(Arg("-outlineBundle"));
  var camera=new GameObject("SquadEye").AddComponent<Camera>();camera.transform.position=new Vector3(1000,0,0);camera.enabled=false;
  camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.fieldOfView=60;camera.aspect=1;
  BeaconChecks(camera);
  var holder=new GameObject("CctvEye").AddComponent<CCTVCamera>();holder.Cam=holder.gameObject.AddComponent<Camera>();holder.Cam.CopyFrom(camera);holder.transform.position=camera.transform.position;holder.CameraIndex=7;
  var hd=holder.gameObject.AddComponent<HDAdditionalCameraData>();Check(CameraRenderProfile.ApplyFeedProfile(holder.Cam,true,true),"CCTV camera takes the Feed profile");string feedSettings=Settings(holder.Cam);
  QuadCameraAssignment.AllAssignedCameras.Add(holder);
  var player=new GameObject("Operator").AddComponent<PlayerControllerB>();player.gameplayCamera=camera;player.actualClientId=123;player.isPlayerControlled=true;player.transform.position=camera.transform.position;
  GameNetworkManager.Instance=new GameNetworkManager{localPlayerController=player};CCTVOperatorStation.OperatorPoseAnchor=player.transform;
  StartOfRound.Instance=new StartOfRound{randomMapSeed=41,allPlayerScripts=new[]{player}};
  NetworkManager.Singleton=new NetworkManager{IsServer=true};NetworkManager.Singleton.ServerTime.Time=100;
  var target=GameObject.CreatePrimitive(PrimitiveType.Cube);target.name="Enemy";target.transform.position=camera.transform.position+Vector3.forward*6;target.AddComponent<EnemyAI>();
  var owner=target.AddComponent<NetworkObject>();owner.IsSpawned=true;owner.NetworkObjectId=17;NetworkManager.Singleton.SpawnManager.SpawnedObjects[17]=owner;
  var mat=new Material(Shader.Find("Unlit/Color"));mat.color=new Color(.15f,.15f,.15f);target.GetComponent<Renderer>().sharedMaterial=mat;
  // Edit mode runs no Awake for a component added from script, so the ping's halo driver would never bind its
  // renderer selector and ShowSquadPing would find no renderer. Add the driver first and bind it the way Awake does.
  if(HaloDriver==null)throw new Exception("CctvOutlineEffectBridge.CctvOutlineTarget not found");var driver=(Behaviour)target.AddComponent(HaloDriver);Invoke(driver,"Awake");
  Physics.SyncTransforms();CctvSquadPing.Initialize();
  var request=new CctvSquadPingMessage{CameraIndex=7,MapSeed=41,Origin=camera.transform.position,Direction=Vector3.forward};
  var channel=CctvMessageChannel<CctvSquadPingMessage>.Instance;
  CctvMessageChannel<CctvSquadPingMessage>.Sender=999;channel.SendServer(request);Check(CctvMessageChannel<CctvSquadPingMessage>.Broadcasts==0,"non-operator cannot broadcast ping");
  CctvMessageChannel<CctvSquadPingMessage>.Sender=123;request.MapSeed=40;channel.SendServer(request);Check(CctvMessageChannel<CctvSquadPingMessage>.Broadcasts==0,"stale round ping rejected");request.MapSeed=41;
  SurveillanceBootstrap.Config.AllowCameraPings.Value=false;channel.SendServer(request);Check(CctvMessageChannel<CctvSquadPingMessage>.Broadcasts==0,"host ping permission enforced");SurveillanceBootstrap.Config.AllowCameraPings.Value=true;
  channel.SendServer(request);Check(CctvMessageChannel<CctvSquadPingMessage>.Broadcasts==1,"host selects actual networked hit and broadcasts once");
  Check(CctvSquadPing.HasActivePings,"ping alone keeps non-operator marker updates alive");
  var outlines=target.GetComponentsInChildren<Outline>();Check(outlines.Length==1&&outlines[0].Highlighted,"enemy receives silhouette component");
  var effect1=camera.GetComponent<OutlineEffect>();var effect2=holder.Cam.GetComponent<OutlineEffect>();Check(effect1!=null&&effect2!=null&&effect1!=effect2,"squad and CCTV cameras retain independent effects");
  Check(effect1.HighlightedOnly&&effect2.HighlightedOnly&&effect1.LeaseName=="cctv-outline"&&effect2.LeaseName=="cctv-outline","squad effects draw highlighted outlines only and keep the cctv-outline lease name");
  Check(Settings(holder.Cam)==feedSettings&&!hd.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.CustomPass),"ping writes no frame setting on the stripped CCTV feed");
  foreach(var outline in outlines){Call(outline,"Awake");Call(outline,"OnEnable");}
  foreach(var effect in new[]{effect1,effect2}){Call(effect,"Awake");Call(effect,"OnEnable");Call(effect,"Start");}
  // The halo pops in from nothing like a vanilla scan node. Nothing renders here, so these checks read what
  // decides the draw (the marker's opacity, the effects' HasActiveOutlines); the HDRP native unit renders it.
  Check(Markers(effect1).Contains(outlines[0])&&Markers(effect2).Contains(outlines[0])&&effect1.sourceCamera==camera&&effect2.sourceCamera==holder.Cam,"both squad effects hold the pinged marker for their own camera");
  Check(outlines[0].color==(int)CctvOutlineChannel.Hostile&&IsColor(OutlineHaloStyle.ChannelColor(outlines[0].color),255,10,0)&&BandAlphas(effect1)==HaloAlphas&&BandAlphas(effect2)==HaloAlphas,"enemy ping draws the halo in red (255,10,0) with band alphas 0.45, 0.18 and hidden 0.40 on both cameras");
  Check(Near(outlines[0].opacity,0f)&&!WouldDraw(effect1)&&!WouldDraw(effect2),"the ping's first frame starts the pop-in: opacity 0, nothing drawn yet");
  float shownAt=(float)Field(driver,"_shownAt");Check(Near((float)Field(driver,"_holdUntil")-shownAt,4f),"the halo holds for the ping's four seconds");
  HaloFrame(driver,0.0667f,3f);Check(Near(outlines[0].opacity,0.3f)&&WouldDraw(effect1)&&WouldDraw(effect2),"pop-in: opacity 0.3 at 0.0667 s, drawn on both cameras");
  HaloFrame(driver,0.25f,3f);Check(Near(outlines[0].opacity,0.8425f),"pop-in: opacity 0.8425 at 0.25 s");
  HaloFrame(driver,0.45f,3f);Check(Near(outlines[0].opacity,1f),"pop-in: full opacity from 0.45 s");
  HaloFrame(driver,2f,2f);shownAt=(float)Field(driver,"_shownAt");
  Check(CctvOutlineEffectBridge.ShowSquadPing(camera,target,CctvOutlineChannel.Hostile,4)&&(float)Field(driver,"_shownAt")==shownAt&&Near(outlines[0].opacity,1f)&&WouldDraw(effect1),"a refresh of a held halo moves the hold only; the pop-in never restarts");
  CctvOutlineEffectBridge.DisableActiveEffect();Check(effect1.enabled&&effect2.enabled,"ordinary target clear cannot disable squad pings");
  target.transform.position+=Vector3.right;Check(outlines[0].transform.IsChildOf(target.transform),"outline follows moving network target");
  NetworkManager.Singleton.ServerTime.Time=103.99;CctvSquadPing.Tick();Check(effect1.enabled&&effect2.enabled,"ping remains visible just before four seconds");
  NetworkManager.Singleton.ServerTime.Time=104.01;CctvSquadPing.Tick();Check(effect1.enabled&&effect2.enabled&&outlines[0].enabled&&(float)Field(driver,"_holdUntil")<=Time.unscaledTime,"ping expiry at four seconds starts the fade: the hold ends, the marker and both effects stay on");
  Check(!CctvSquadPing.HasActivePings,"expired ping releases non-operator update gate");
  HaloFrame(driver,1.02f,-0.02f);Check(Near(outlines[0].opacity,1f)&&WouldDraw(effect1)&&WouldDraw(effect2),"fade: full opacity for its first 0.0333 s");
  HaloFrame(driver,1.1167f,-0.1167f);Check(Near(outlines[0].opacity,0.3f)&&effect1.enabled&&effect2.enabled,"fade: opacity 0.3 at 0.1167 s");
  HaloFrame(driver,1.2f,-0.2f);Check(Near(outlines[0].opacity,0.0857f)&&outlines[0].enabled&&WouldDraw(effect1)&&WouldDraw(effect2),"fade: opacity 0.0857 at 0.2 s, still drawn");
  HaloFrame(driver,1.25f,-0.25f);Check(!outlines[0].enabled&&!WouldDraw(effect1)&&!effect1.enabled&&!effect2.enabled,"the fade ends after 0.2333 s: the marker and both squad effects go off");
  Check(Settings(holder.Cam)==feedSettings,"CCTV feed frame settings unchanged after expiry");
  Check(CctvOutlineEffectBridge.ShowSquadPing(camera,target,CctvOutlineChannel.Hostile,4)&&outlines[0].enabled&&Near(outlines[0].opacity,0f)&&effect1.enabled,"a fresh ping after the fade reuses the marker and pops in again from nothing");
  CctvOutlineEffectBridge.ClearSquadPing(target);Check(outlines[0].enabled&&driver.enabled&&(float)Field(driver,"_holdUntil")<=Time.unscaledTime,"clearing a ping fades its halo instead of hiding it at once");
  HaloFrame(driver,1.1167f,-0.1167f);Check(Near(outlines[0].opacity,0.3f),"the cleared halo fades");
  Check(CctvOutlineEffectBridge.ShowSquadPing(camera,target,CctvOutlineChannel.Hostile,4)&&target.GetComponentsInChildren<Outline>(true).Length==1&&Near(outlines[0].opacity,0.3f)&&Near((float)Field(driver,"_holdUntil")-(float)Field(driver,"_shownAt"),4.0667f),"a ping during the fade reuses the marker and resumes from the opacity on screen, without a jump");
  CctvOutlineEffectBridge.ClearSquadPing(target);CctvOutlineEffectBridge.ClearSquadCameras();Check(effect1.enabled&&outlines[0].enabled,"the squad effect stays on until the last halo's fade ends");
  CctvSquadPing.Clear();Check(!effect1.enabled&&!outlines[0].enabled&&!driver.enabled&&!WouldDraw(effect1),"a reset removes a held or fading halo and the squad effects at once, without the fade");
  SharedHaloChecks(camera,target,driver,outlines[0],effect1);
  HighlightedOnlyResetChecks(camera,holder.Cam,target,driver,outlines[0],effect1,effect2);
  ChannelRuleChecks();
  SquadPingChannelChecks(camera);
  var parent=new GameObject("RepeatedTile").transform;parent.position=new Vector3(40,0,0);var a=new GameObject("Door(Clone)/A").transform;a.SetParent(parent);var b=new GameObject(a.name).transform;b.SetParent(parent);b.localPosition=Vector3.right;
  string path=CctvPingTargetPath.Capture(b,null);Check(CctvPingTargetPath.Resolve(path,null,b.position)==b,"static same-name doorway identity and escaped slash round-trip");
  Check(CctvPingTargetPath.Resolve(path,null,b.position+Vector3.one*10)==null,"wrong static scene position rejected");
  string sub=CctvPingTargetPath.Capture(b,parent);Check(CctvPingTargetPath.Resolve(sub,parent,Vector3.zero)==b,"network root relative path resolves duplicate child");
  var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=camera.transform.position+Vector3.forward*2;wall.transform.localScale=new Vector3(10,10,.2f);Physics.SyncTransforms();Check(CctvSquadPing.TryRayHit(camera.transform.position,Vector3.forward,out var hit)&&hit.collider.gameObject==wall,"foreground opaque geometry blocks target behind it");
  CctvSquadPing.Shutdown();LeaseChecks();Debug.Log("CCTV SQUAD PING CHECKS PASSED");
 }
}
