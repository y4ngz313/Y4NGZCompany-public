using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Contracted's objective-hint host on the BUILT Y4NGZCore.dll: a registry-only OutlineEffect on a hidden child of the
// gameplay camera that draws channel 2 (Blue) through the HDRP custom pass on that camera only. The gameplay camera's
// Blue count is the positive control that channel 2 draws Blue through the shipped halo shader; the feed's count shows
// the hint never reaches the CCTV display, alone or beside a live squad ping.
public static class ObjectiveHintHostChecks
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    const string Outlines = "Y4NGZCompany.ShipSystems.Rendering.Outlines.";
    const string Surveillance = "Y4NGZCompany.ShipSystems.Surveillance.";
    const string HostName = "Y4NGZ_ObjectiveHintOutlineHost";
    const string LeaseName = "contracted-objective-hint";
    const int HintChannel = 2;
    // The hint halo blends (0,178,255) at near-band alpha 0.45 in display space, so a halo pixel's b - r is
    // 255 x 0.45 = 115 on a neutral scene whatever its brightness; the far band and hidden parts reach 46 and the
    // red squad halo's b - r is negative. 80 counts the visible near band of the Blue halo and nothing else.
    const int HaloBlueExcess = 80;
    // The squad halo's red near band, r - max(g, b), as the scenario counts it.
    const int HaloRedExcess = 80;
    // A frame without the hint may show this many more Blue pixels than the baseline's worst frame: the 5-pixel
    // allowance the scenario gives a halo-free frame. A hint halo adds at least the halo floor (30 or more near-band
    // pixels), so the allowance cannot hide one.
    const int BaselineSlack = 5;

    struct Counts { public int Blue, Red; }

    public static IEnumerator Run(Assembly core, Assembly cctv, Camera gameplay, RenderTexture gameplayTarget, Camera feed,
        RenderTexture feedDisplay, Renderer target, Func<Camera, Rect> targetBox, Func<RenderTexture, Camera, int> haloFloor,
        Func<RenderTexture, Color32[]> read, Action<RenderTexture, string> save, Action<bool, string> check, Action<string> record)
    {
        Type effectType = core.GetType(Outlines + "OutlineEffect", true);
        Type markerType = core.GetType(Outlines + "Outline", true);
        Type bridge = cctv.GetType(Surveillance + "CctvOutlineEffectBridge", true);
        Type channelType = cctv.GetType(Surveillance + "CctvOutlineChannel", true);
        MethodInfo attach = Method(effectType, "AttachRegistryHost", typeof(Camera), typeof(string), typeof(string));
        MethodInfo setTarget = Method(effectType, "SetTarget", typeof(Renderer), typeof(int), typeof(float));
        MethodInfo removeTarget = Method(effectType, "RemoveTarget", typeof(Renderer));
        MethodInfo showPing = Method(bridge, "ShowSquadPing", typeof(Camera), typeof(GameObject), channelType, typeof(float));
        MethodInfo preparePing = Method(bridge, "PrepareSquadCamera", typeof(Camera));
        MethodInfo clearPing = Method(bridge, "ClearSquadPing", typeof(GameObject));
        MethodInfo clearPingCameras = Method(bridge, "ClearSquadCameras");
        object hostile = Enum.ToObject(channelType, 0);

        var feedBaseline = new List<Counts>(); var gameplayBaseline = new List<Counts>();
        yield return Collect(1.2f, feedBaseline, gameplayBaseline, null);
        record("HDRP_HINT_BLUE phase=baseline feed " + Describe(feedBaseline) + " gameplay " + Describe(gameplayBaseline));
        check(feedBaseline.Count > 0 && gameplayBaseline.Count > 0,
            "objective hint baseline: the feed and the gameplay camera render without a hint (" + feedBaseline.Count + "/" + gameplayBaseline.Count + " frames)");
        int feedBlueCeiling = Math.Max(0, MaxBlue(feedBaseline)) + BaselineSlack;
        int gameplayBlueCeiling = Math.Max(0, MaxBlue(gameplayBaseline)) + BaselineSlack;
        int gameplayBlueFloor = Math.Max(0, MaxBlue(gameplayBaseline)) + haloFloor(gameplayTarget, gameplay);
        int feedRedFloor = haloFloor(feedDisplay, feed);

        int markersBefore = target.GetComponents(markerType).Length;
        var effect = (Behaviour)Invoke(attach, null, gameplay, HostName, LeaseName);
        check(effect != null, "objective hint (a): AttachRegistryHost builds a host on the gameplay camera");
        if (effect == null) yield break;
        GameObject host = effect.gameObject;
        GameObject second = null;
        try
        {
            // (a) The host's shape and flags.
            var hostCamera = host.GetComponent<Camera>();
            check(host.name == HostName && host.transform.parent == gameplay.transform && host.activeSelf && effect.isActiveAndEnabled,
                "objective hint (a): " + HostName + " is a live child of the gameplay camera (parent " +
                (host.transform.parent != null ? host.transform.parent.name : "none") + ")");
            check(hostCamera != null && !hostCamera.enabled && hostCamera.cullingMask == 0,
                "objective hint (a): the host's own Camera is off with an empty culling mask");
            var source = (Camera)Get(effectType, effect, "sourceCamera");
            bool shared = (bool)Get(effectType, effect, "DrawsSharedOutlines"), disabledTargets = (bool)Get(effectType, effect, "DrawsDisabledTargets");
            bool debugLogs = (bool)Get(effectType, effect, "LogsAtDebug"), feedMode = (bool)Get(effectType, effect, "_feedMode");
            string lease = (string)Get(effectType, effect, "LeaseName");
            record("HDRP_HINT_HOST source=" + (source != null ? source.name : "none") + " drawsShared=" + shared + " drawsDisabledTargets=" + disabledTargets +
                " logsAtDebug=" + debugLogs + " lease=" + lease + " feedMode=" + feedMode);
            check(source == gameplay && !shared && disabledTargets && debugLogs && lease == LeaseName && !feedMode,
                "objective hint (a): registry-only effect drawing on the gameplay camera (no shared markers, disabled targets drawn, Debug logs, lease " +
                LeaseName + ", no feed overlay)");

            // (b) Opacity 0 keeps the custom pass off and draws nothing; opacity 1 turns it on.
            Invoke(setTarget, effect, target, HintChannel, 0f);
            yield return null;
            Behaviour volume = PassVolume(effectType, effect);
            check(volume != null && !volume.enabled, "objective hint (b): at opacity 0 the custom pass volume stays off (" + VolumeState(volume) + ")");
            var gameplayZero = new List<Counts>();
            yield return Collect(0.3f, null, gameplayZero, null);
            record("HDRP_HINT_BLUE phase=opacity0 gameplay " + Describe(gameplayZero));
            check(gameplayZero.Count > 0 && MaxBlue(gameplayZero) <= gameplayBlueCeiling,
                "objective hint (b): at opacity 0 the gameplay camera shows no Blue halo (max " + MaxBlue(gameplayZero) + ", ceiling " + gameplayBlueCeiling + ")");
            Invoke(setTarget, effect, target, HintChannel, 1f);
            yield return null;
            volume = PassVolume(effectType, effect);
            int count = TargetCount(effectType, effect);
            check(volume != null && volume.enabled && count == 1,
                "objective hint (b): opacity 1 turns the custom pass volume on and updates the entry in place (" + VolumeState(volume) + ", " + count + " targets)");
            int markersAfter = target.GetComponents(markerType).Length;
            check(markersAfter == markersBefore,
                "objective hint (a): SetTarget adds no Outline marker to the target (markers before " + markersBefore + ", after " + markersAfter + ")");

            // (c) Hint live: Blue on the gameplay camera, nothing on the feed.
            var feedHint = new List<Counts>(); var gameplayHint = new List<Counts>();
            yield return Collect(1.2f, feedHint, gameplayHint, null);
            save(gameplayTarget, "gameplay-hint.png"); save(feedDisplay, "feed-hint.png");
            record("HDRP_HINT_BLUE phase=hint gameplayFloor=" + gameplayBlueFloor + " feedCeiling=" + feedBlueCeiling +
                " feed " + Describe(feedHint) + " gameplay " + Describe(gameplayHint));
            check(gameplayHint.Count > 0 && gameplayHint.All(c => c.Blue >= gameplayBlueFloor),
                "objective hint (c): every gameplay frame shows the Blue near band (min " + MinBlue(gameplayHint) + ", floor " + gameplayBlueFloor +
                "); positive control that channel 2 draws Blue through the shipped halo shader");
            check(feedHint.Count > 0 && MaxBlue(feedHint) <= feedBlueCeiling,
                "objective hint (c): the CCTV feed shows no Blue while the hint is live (max " + MaxBlue(feedHint) + ", ceiling " + feedBlueCeiling + ")");

            // (d) The same beside a live red squad ping, re-asserted every frame as CctvSquadPing.Tick does.
            GameObject root = target.gameObject;
            Action prepare = () =>
            {
                Invoke(preparePing, null, gameplay);
                Invoke(preparePing, null, feed);
            };
            check((bool)Invoke(showPing, null, gameplay, root, hostile, 4f), "objective hint (d): the bridge accepts a hostile squad ping beside the hint");
            var feedSquad = new List<Counts>(); var gameplaySquad = new List<Counts>();
            try
            {
                // Past the squad halo's 0.45 s pop-in, so its red near band is up for the whole window.
                yield return Collect(0.5f, null, null, prepare);
                yield return Collect(1.2f, feedSquad, gameplaySquad, prepare);
                save(feedDisplay, "feed-hint-squad.png"); save(gameplayTarget, "gameplay-hint-squad.png");
            }
            finally
            {
                Invoke(clearPing, null, root);
                Invoke(clearPingCameras, null);
            }
            record("HDRP_HINT_BLUE phase=hint+squad feedRedFloor=" + feedRedFloor + " feedCeiling=" + feedBlueCeiling +
                " feed " + Describe(feedSquad) + " gameplay " + Describe(gameplaySquad));
            int redFrames = feedSquad.Count(c => c.Red >= feedRedFloor);
            check(feedSquad.Count > 0 && redFrames * 2 >= feedSquad.Count,
                "objective hint (d): the squad ping's red halo is live on the feed (" + redFrames + "/" + feedSquad.Count + " frames with at least " + feedRedFloor + " red pixels)");
            check(feedSquad.Count > 0 && MaxBlue(feedSquad) <= feedBlueCeiling,
                "objective hint (d): with a squad ping live the feed still shows no Blue (max " + MaxBlue(feedSquad) + ", ceiling " + feedBlueCeiling + ")");
            // The cleared squad halo fades for 0.2333 s; the squad effects go off when it ends.
            yield return Collect(0.5f, null, null, null);

            // (e) A second target, then RemoveTarget one at a time.
            second = GameObject.CreatePrimitive(PrimitiveType.Cube);
            second.name = "HintSecondTarget";
            second.transform.position = new Vector3(0f, 0f, -5f);
            second.transform.localScale = Vector3.one * 0.3f;
            Renderer secondRenderer = second.GetComponent<Renderer>();
            Invoke(setTarget, effect, secondRenderer, HintChannel, 1f);
            count = TargetCount(effectType, effect);
            int secondMarkers = second.GetComponents(markerType).Length;
            check(count == 2 && secondMarkers == 0,
                "objective hint (e): a second target adds a second entry and no Outline marker (" + count + " targets, " + secondMarkers + " markers)");
            Invoke(removeTarget, effect, secondRenderer);
            count = TargetCount(effectType, effect);
            yield return null;
            volume = PassVolume(effectType, effect);
            check(count == 1 && volume != null && volume.enabled,
                "objective hint (e): RemoveTarget on the second leaves one entry and the volume on (" + count + " targets, " + VolumeState(volume) + ")");
            Invoke(removeTarget, effect, target);
            count = TargetCount(effectType, effect);
            yield return null;
            volume = PassVolume(effectType, effect);
            check(count == 0 && volume != null && !volume.enabled,
                "objective hint (e): RemoveTarget on the last entry turns the volume off (" + count + " targets, " + VolumeState(volume) + ")");
        }
        finally
        {
            if (second != null) UnityEngine.Object.Destroy(second);
            if (host != null) UnityEngine.Object.Destroy(host);
        }
        // Destroy lands at the end of the frame; the effect's OnDestroy then destroys its volume.
        yield return null;
        yield return null;

        // Reads each held texture on the coroutine step after its camera rendered, outside rendering, as the
        // scenario's Collect does. everyFrame runs once per step before the yield.
        IEnumerator Collect(float seconds, List<Counts> feedCounts, List<Counts> gameplayCounts, Action everyFrame)
        {
            bool feedRendered = false, gameplayRendered = false;
            Action<ScriptableRenderContext, Camera> observe = (context, camera) =>
            {
                if (camera == feed) feedRendered = true;
                if (camera == gameplay) gameplayRendered = true;
            };
            RenderPipelineManager.endCameraRendering += observe;
            try
            {
                float end = Time.unscaledTime + seconds;
                while (true)
                {
                    if (feedRendered)
                    {
                        if (feedCounts != null) feedCounts.Add(Measure(feedDisplay, feed));
                        feedRendered = false;
                    }
                    if (gameplayRendered)
                    {
                        if (gameplayCounts != null) gameplayCounts.Add(Measure(gameplayTarget, gameplay));
                        gameplayRendered = false;
                    }
                    if (Time.unscaledTime >= end) break;
                    if (everyFrame != null) everyFrame();
                    yield return null;
                }
            }
            finally
            {
                RenderPipelineManager.endCameraRendering -= observe;
            }
        }

        // Blue: pixels outside the target's projected box and its vertical mirror (the bake may present the frame
        // flipped). Red: the whole frame, so the squad halo's near band counts wherever the bake puts it; the room is
        // neutral gray, so nothing else in it is red.
        Counts Measure(RenderTexture texture, Camera camera)
        {
            Color32[] pixels = read(texture);
            int width = texture.width, height = texture.height;
            Rect box = targetBox(camera);
            Rect mirror = new Rect(box.xMin, 1f - box.yMax, box.width, box.height);
            var counts = new Counts();
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    Color32 p = pixels[y * width + x];
                    if (p.r - Math.Max(p.g, p.b) >= HaloRedExcess) counts.Red++;
                    if (p.b - p.r < HaloBlueExcess) continue;
                    var uv = new Vector2((x + 0.5f) / width, v);
                    if (!box.Contains(uv) && !mirror.Contains(uv)) counts.Blue++;
                }
            }
            return counts;
        }
    }

    static int MaxBlue(List<Counts> counts) => counts.Count > 0 ? counts.Max(c => c.Blue) : -1;
    static int MinBlue(List<Counts> counts) => counts.Count > 0 ? counts.Min(c => c.Blue) : -1;

    static string Describe(List<Counts> counts) => counts.Count == 0 ? "frames=0" :
        "frames=" + counts.Count + " blue=" + MinBlue(counts) + ".." + MaxBlue(counts) +
        " red=" + counts.Min(c => c.Red) + ".." + counts.Max(c => c.Red);

    static Behaviour PassVolume(Type effectType, Behaviour effect) => (Behaviour)Get(effectType, effect, "_customPassVolume");

    static string VolumeState(Behaviour volume) => volume == null ? "no volume" : "volume enabled=" + volume.enabled;

    static int TargetCount(Type effectType, Behaviour effect) => (int)Get(effectType, effect, "TargetCount");

    static object Get(Type type, object instance, string name)
    {
        PropertyInfo property = type.GetProperty(name, All);
        if (property != null) return property.GetValue(instance);
        FieldInfo field = type.GetField(name, All);
        if (field == null) throw new InvalidOperationException(type.Name + "." + name + " is missing");
        return field.GetValue(instance);
    }

    static MethodInfo Method(Type type, string name, params Type[] parameters)
    {
        MethodInfo method = type.GetMethod(name, All, null, parameters, null);
        if (method == null) throw new InvalidOperationException(type.Name + "." + name + "(" + string.Join(", ", parameters.Select(p => p.Name)) + ") is missing");
        return method;
    }

    static object Invoke(MethodInfo method, object instance, params object[] args)
    {
        try { return method.Invoke(instance, args); }
        catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
    }
}
