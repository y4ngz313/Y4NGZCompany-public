using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class CctvRenderSchedulerChecks
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    const string Surveillance = "Y4NGZCompany.ShipSystems.Surveillance.";

    public static IEnumerator Run(Assembly cctv, Camera feed, Action<bool, string> check, Action<string> record)
    {
        Type scheduler = cctv.GetType(Surveillance + "CctvRenderScheduler", true);
        Type clientType = cctv.GetType(Surveillance + "CctvRenderClient", true);
        Type display = cctv.GetType(Surveillance + "CCTVVanillaMonitorDisplay", true);
        Type turret = cctv.GetType(Surveillance + "ShipTurretController", true);
        Type focus = cctv.GetType(Surveillance + "MonitorFocus", true);
        Type bridge = cctv.GetType(Surveillance + "CCTVShipSystemsBridge", true);
        MethodInfo request = scheduler.GetMethod("Request", All);
        MethodInfo cancel = scheduler.GetMethod("Cancel", All);
        Action pump = (Action)Delegate.CreateDelegate(typeof(Action), scheduler.GetMethod("Pump", All));
        Action cancelAll = (Action)Delegate.CreateDelegate(typeof(Action), scheduler.GetMethod("CancelAll", All));
        var clients = Enumerable.Range(0, 4).Select(i => Enum.ToObject(clientType, i)).ToArray();
        var left = (Camera)Get(display, "_leftCamera");
        var right = (Camera)Get(display, "_rightCamera");
        if (left == null || right == null) throw new InvalidOperationException("contention fixture requires both production compositor cameras");

        var cameraObject = new GameObject("SchedulerFixture_TurretRenderCamera");
        Camera turretCamera = cameraObject.AddComponent<Camera>();
        turretCamera.CopyFrom(feed);
        turretCamera.enabled = false;
        turretCamera.cullingMask = 0;
        cameraObject.AddComponent<HDAdditionalCameraData>();
        var target = new RenderTexture(128, 128, 24);
        target.Create();
        var throttle = (Behaviour)feed.GetComponent(cctv.GetType("Y4NGZCompany.Facility.Cameras.CCTVCameraThrottle", true));
        bool throttleEnabled = throttle != null && throttle.enabled;
        bool feedEnabled = feed.enabled;
        object oldCamera = Get(turret, "_camera"), oldTarget = Get(turret, "_renderTexture");
        object oldPage = Get(focus, "_turretPageActive");
        object oldUnlocked = Get(bridge, "_cachedHasTurretUpgrade"), oldUntil = Get(bridge, "_turretCacheValidUntil");
        var cameras = new[] { feed, turretCamera, left, right };
        var observations = cameras.ToDictionary(camera => camera, camera => new List<float>());
        var frames = new Dictionary<int, int>();
        Action<ScriptableRenderContext, Camera> observe = (context, camera) =>
        {
            if (!observations.TryGetValue(camera, out List<float> times)) return;
            times.Add(Time.unscaledTime);
            frames.TryGetValue(Time.frameCount, out int count);
            frames[Time.frameCount] = count + 1;
        };
        try
        {
            cancelAll();
            if (throttle != null) throttle.enabled = false;
            feed.enabled = false;
            Set(turret, "_camera", turretCamera);
            Set(turret, "_renderTexture", target);
            Set(focus, "_turretPageActive", true);
            Set(bridge, "_cachedHasTurretUpgrade", true);
            Set(bridge, "_turretCacheValidUntil", float.MaxValue);
            RenderPipelineManager.beginCameraRendering += observe;

            yield return null;
            // No callback substitution: all four fixed production callbacks render actual cameras.
            foreach (object client in clients) request.Invoke(null, new[] { client, (object)0f, false });
            for (int frame = 0; frame < 4; frame++)
            {
                pump();
                pump(); // A second caller in the same Unity frame must not get another render.
                yield return null;
            }
            check(observations.Values.All(times => times.Count == 1) && frames.Count == 4 && frames.Values.All(count => count == 1),
                "four simultaneously eligible production clients each render once in four frames, despite duplicate Pump calls");

            yield return Demand("configured cadence", 0.2f, false, 1.2f, 0.2f);
            yield return Demand("dirty bypass", 1f, true, 0.75f, 1f / 30f);
            yield return Demand("dirty bypass faster-than-cap request", 0.001f, true, 0.75f, 1f / 30f);
            check(frames.Values.All(count => count <= 1), "all-client contention never exceeds one actual manual camera render per Unity frame");

            cancelAll();
            int beforeCancel = observations.Values.Sum(times => times.Count);
            request.Invoke(null, new[] { clients[0], (object)0f, false });
            cancel.Invoke(null, new[] { clients[0] });
            yield return null;
            pump();
            check(observations.Values.Sum(times => times.Count) == beforeCancel,
                "cancelling a queued snapshot prevents its render without consuming another client's budget");
        }
        finally
        {
            RenderPipelineManager.beginCameraRendering -= observe;
            cancelAll();
            Set(turret, "_camera", oldCamera);
            Set(turret, "_renderTexture", oldTarget);
            Set(focus, "_turretPageActive", oldPage);
            Set(bridge, "_cachedHasTurretUpgrade", oldUnlocked);
            Set(bridge, "_turretCacheValidUntil", oldUntil);
            if (throttle != null) throttle.enabled = throttleEnabled;
            feed.enabled = feedEnabled;
            turretCamera.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(cameraObject);
        }

        IEnumerator Demand(string name, float cadence, bool bypass, float duration, float minimumInterval)
        {
            cancelAll();
            var starts = cameras.ToDictionary(camera => camera, camera => observations[camera].Count);
            float end = Time.unscaledTime + duration;
            while (Time.unscaledTime < end)
            {
                foreach (object client in clients) request.Invoke(null, new[] { client, (object)cadence, bypass });
                pump();
                pump();
                yield return null;
            }
            foreach (Camera camera in cameras)
            {
                List<float> times = observations[camera];
                int start = starts[camera];
                float shortest = float.PositiveInfinity;
                for (int i = start + 1; i < times.Count; i++) shortest = Mathf.Min(shortest, times[i] - times[i - 1]);
                check(times.Count - start >= 2 && shortest + 0.0001f >= minimumInterval,
                    name + ": " + camera.name + " progresses without violating its render interval");
                record("SCHEDULER_CONTENTION phase=" + name + " camera=" + camera.name +
                    " renders=" + (times.Count - start) + " minimumInterval=" + shortest.ToString("0.0000"));
            }
        }
    }

    /// <summary>
    /// #1262 P9. Nobody observing the monitor (focus off, no wall renderer in view) means no
    /// compositor render at all, including the first pass after a mode or power reset
    /// (<c>_lastCompositorRenderAt</c> back to 0 with both dirty flags set), and a feed
    /// snapshot request left over from focus is dropped rather than served unfocused.
    /// Restoring either unobserved path fails this row.
    /// </summary>
    public static IEnumerator RunUnobserved(Assembly cctv, Camera feed, Action tick, Action<bool, string> check, Action<string> record)
    {
        Type scheduler = cctv.GetType(Surveillance + "CctvRenderScheduler", true);
        Type clientType = cctv.GetType(Surveillance + "CctvRenderClient", true);
        Type display = cctv.GetType(Surveillance + "CCTVVanillaMonitorDisplay", true);
        Type focus = cctv.GetType(Surveillance + "MonitorFocus", true);
        PropertyInfo focused = focus.GetProperty("IsFocused", All);
        MethodInfo request = scheduler.GetMethod("Request", All);
        MethodInfo isPending = scheduler.GetMethod("IsPending", All);
        Action pump = (Action)Delegate.CreateDelegate(typeof(Action), scheduler.GetMethod("Pump", All));
        Action cancelAll = (Action)Delegate.CreateDelegate(typeof(Action), scheduler.GetMethod("CancelAll", All));
        object snapshot = Enum.ToObject(clientType, 0);
        var left = (Camera)Get(display, "_leftCamera");
        var right = (Camera)Get(display, "_rightCamera");
        if (left == null || right == null) throw new InvalidOperationException("unobserved fixture requires both production compositor cameras");

        bool wasFocused = (bool)focused.GetValue(null);
        bool feedEnabled = feed.enabled;
        // The 30 s suppression report zeroes the counter this row reads; hold it off.
        object reportAt = Get(display, "_nextSuppressionReportAt");
        var watched = new HashSet<Camera> { feed, left, right };
        var rendered = new List<string>();
        Action<ScriptableRenderContext, Camera> observe = (context, camera) =>
        {
            if (watched.Contains(camera)) rendered.Add(camera.name + "@" + Time.frameCount);
        };
        try
        {
            cancelAll();
            feed.enabled = false;
            focused.SetValue(null, false);
            bool visible = (bool)display.GetMethod("IsMonitorWorkVisible", All).Invoke(null, null);
            if (visible) throw new InvalidOperationException("unobserved fixture expects the monitor wall out of view while unfocused");
            Set(display, "_lastCompositorRenderAt", 0f);
            Set(display, "_compositorDirty", true);
            Set(display, "_rightCompositorDirty", true);
            Set(display, "_nextSuppressionReportAt", Time.unscaledTime + 3600f);
            long suppressedBefore = (long)Get(display, "_suppressedUnobservedRepaints");
            RenderPipelineManager.beginCameraRendering += observe;
            request.Invoke(null, new[] { snapshot, (object)0f, true });
            // At least 30 ticks and half a second: longer than the scheduler's 1/30 s bypass floor,
            // so a restored first-render bypass cannot hide behind fast editor frames.
            int frames = 0;
            float end = Time.unscaledTime + 0.5f;
            while (frames < 30 || Time.unscaledTime < end)
            {
                tick();
                pump();
                frames++;
                yield return null;
            }
            long suppressed = (long)Get(display, "_suppressedUnobservedRepaints") - suppressedBefore;
            record("SCHEDULER_UNOBSERVED frames=" + frames + " suppressed=" + suppressed + " renders=[" + string.Join(",", rendered) + "] snapshotPending=" + isPending.Invoke(null, new[] { snapshot }));
            check(suppressed >= frames, "unobserved monitor: every tick reached the observability gate (" + suppressed + " suppressed over " + frames + " frames)");
            check(rendered.Count == 0,
                "unobserved monitor: no compositor or feed render from the first tick after a reset (" + rendered.Count + " observed)");
            check(!(bool)isPending.Invoke(null, new[] { snapshot }),
                "a feed snapshot request left over from focus is dropped while unfocused, not kept pending");
        }
        finally
        {
            RenderPipelineManager.beginCameraRendering -= observe;
            cancelAll();
            focused.SetValue(null, wasFocused);
            feed.enabled = feedEnabled;
            Set(display, "_nextSuppressionReportAt", reportAt);
        }
    }

    static object Get(Type type, string field) => type.GetField(field, All).GetValue(null);
    static void Set(Type type, string field, object value) => type.GetField(field, All).SetValue(null, value);
}
