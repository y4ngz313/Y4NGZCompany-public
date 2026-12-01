using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Debug = UnityEngine.Debug;

// Play Mode HDRP fixture over the BUILT LethalCCTV.dll and Y4NGZCore.dll. Everything under
// test is production code reached by reflection: QuadMonitor.Spawn allocates the feed RTs and starts
// NightVisionBaker, QuadCameraAssignment.Assign binds the feed (Feed profile, throttle, bake
// registration), CctvOutlineEffectBridge draws the ping, CameraRenderProfile holds the leases and
// FeedGuard revokes them, CCTVVanillaMonitorDisplay.Tick + CctvRenderScheduler.Pump run every frame.
// The fixture supplies only what a ship scene would: a lit textured room, a monitor-wall stand-in,
// a gameplay camera, the purchase/focus state, a BepInEx config file and TMP settings.
public class CctvSquadPingHdrpChecks : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    const float BaselineTickAverageMs = 4.549f, BaselineTickWorstMs = 47.13f;
    // The halo blends (255,10,0) over the scene at near-band alpha 0.45 in sRGB display space, so a halo
    // pixel's red excess, r - max(g, b), is 245 x 0.45 x opacity = 110 on a neutral scene whatever its brightness;
    // the far band (0.18) and hidden parts (0.45 x 0.40) reach 44. 80 counts the near band of visible parts from 73%
    // pop-in opacity up and nothing else (the night-vision bake's tint is near-neutral).
    const int HaloRedExcess = 80;
    // OutlineHaloStyle.FadeOutSeconds: a cleared ping's halo fades this long, and the squad effects stay on until then.
    const float HaloFadeSeconds = 0.2333f;
    static readonly List<string> CapturedLog = new List<string>();
    static int _guardCompletionFrame = -1;
    static long _guardCompletionTicks;
    static string _guardEffect, _guardLogPrefix, _guardRecord;

    Assembly _cctv, _core;
    readonly List<string> _results = new List<string>();
    readonly List<string> _exceptions = new List<string>();
    readonly List<string> _driverErrors = new List<string>();
    bool _pass = true;
    string _output;

    Camera _feed, _gameplay;
    RenderTexture _gameplayTarget;
    GameObject _target;
    HDAdditionalLightData _keyLight;
    object _blackLease;
    readonly List<int> _firstGuardSourceFrames = new List<int>(2);
    RenderTexture _rawFeed;
    bool _driving, _timing, _pingActive;
    float _pingIssuedAt;
    Action _tick, _pump;
    Action<Camera> _prepareSquadCamera;
    readonly List<double> _tickMs = new List<double>(2048), _pumpMs = new List<double>(2048), _pingMs = new List<double>(2048);
    readonly List<Camera> _manualCameras = new List<Camera>(4);
    int _manualFrame = -1, _manualInFrame, _manualTotal, _manualFrames, _manualMaximum;
    int _feedAutoRenders;

    static string Arg(string key)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, key);
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Missing command-line argument " + key);
        return args[index + 1];
    }

    void Record(string line) { _results.Add(line); Debug.Log(line); }
    void Check(bool ok, string message) { Record((ok ? "PASS " : "FAIL ") + message); _pass &= ok; }
    static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException("fixture prerequisite failed: " + message); }

    Type T(string fullName)
    {
        Type type = _cctv.GetType(fullName) ?? _core.GetType(fullName);
        Require(type != null, "type " + fullName + " present in the candidate assemblies");
        return type;
    }

    static object Get(Type type, object instance, string name)
    {
        PropertyInfo property = type.GetProperty(name, All);
        if (property != null) return property.GetValue(instance);
        FieldInfo field = type.GetField(name, All);
        Require(field != null, type.Name + "." + name + " exists");
        return field.GetValue(instance);
    }

    static void Set(Type type, object instance, string name, object value)
    {
        PropertyInfo property = type.GetProperty(name, All);
        if (property != null)
        {
            MethodInfo setter = property.GetSetMethod(true);
            Require(setter != null, type.Name + "." + name + " has a setter");
            setter.Invoke(instance, new[] { value });
            return;
        }
        FieldInfo field = type.GetField(name, All);
        Require(field != null, type.Name + "." + name + " exists");
        field.SetValue(instance, value);
    }

    static object Call(Type type, object instance, string name, params object[] args)
    {
        MethodInfo[] candidates = type.GetMethods(All).Where(m => m.Name == name && m.GetParameters().Length == args.Length).ToArray();
        Require(candidates.Length == 1, type.Name + "." + name + "/" + args.Length + " resolves to one method (found " + candidates.Length + ")");
        try { return candidates[0].Invoke(instance, args); }
        catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
    }

    static Action StaticAction(Type type, string name)
    {
        MethodInfo method = type.GetMethod(name, All, null, Type.EmptyTypes, null);
        Require(method != null, type.Name + "." + name + "() exists");
        return (Action)Delegate.CreateDelegate(typeof(Action), method);
    }

    static void LogPostfix(object data)
    {
        string text = data != null ? data.ToString() : string.Empty;
        lock (CapturedLog) CapturedLog.Add(text);
        if (_guardLogPrefix != null && text.Contains(_guardLogPrefix))
        {
            _guardCompletionFrame = Time.frameCount;
            _guardCompletionTicks = Stopwatch.GetTimestamp();
            _guardRecord = text;
        }
        Debug.Log("CCTV_LOG " + text);
    }

    static bool PurchasedPrefix(ref bool __result) { __result = true; return false; }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        Application.targetFrameRate = 120;
        QualitySettings.vSyncCount = 0;
        Application.logMessageReceived += (condition, stack, type) =>
        {
            if (type == LogType.Exception) _exceptions.Add(condition + "\n" + stack);
        };
        _output = Arg("-reviewOutput");
        Directory.CreateDirectory(_output);
        Harmony harmony = null;
        IEnumerator scenario = null;
        try
        {
            harmony = PrepareAssemblies();
            BuildScene();
            scenario = Scenario();
        }
        catch (Exception ex)
        {
            Check(false, "fixture setup: " + ex);
        }

        // Nested steps run on this frame loop, so any throw anywhere in the scenario is caught here.
        var steps = new Stack<IEnumerator>();
        if (scenario != null) steps.Push(scenario);
        while (steps.Count > 0)
        {
            IEnumerator step = steps.Peek();
            bool more;
            try { more = step.MoveNext(); }
            catch (Exception ex) { Check(false, "scenario threw: " + ex); break; }
            if (!more) { steps.Pop(); continue; }
            if (step.Current is IEnumerator nested) { steps.Push(nested); continue; }
            yield return step.Current;
        }

        _driving = false;
        Check(_driverErrors.Count == 0, "Tick/Pump driver ran without exceptions (" + _driverErrors.Count + ")" + (_driverErrors.Count > 0 ? ": " + _driverErrors[0] : string.Empty));
        Check(_exceptions.Count == 0, "no Unity exceptions during the run (" + _exceptions.Count + ")" + (_exceptions.Count > 0 ? ": " + _exceptions[0] : string.Empty));
        Record(_pass ? "CCTV HDRP OUTLINE CHECKS PASSED" : "CCTV HDRP OUTLINE CHECKS FAILED");
        File.WriteAllLines(Path.Combine(_output, "results.txt"), _results);
        try { harmony?.UnpatchSelf(); } catch { }
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(_pass ? 0 : 1);
#endif
    }

    Harmony PrepareAssemblies()
    {
        string cctvPath = Arg("-cctvAssembly"), corePath = Arg("-coreAssembly"), profile = Arg("-fixtureDependencies");
        string candidateDirectory = Path.GetDirectoryName(cctvPath);
        // Candidate directory first, then BepInEx core, then profile plugins. The profile's own deployed
        // LethalCCTV/Y4NGZCore copies are never eligible: the candidate is the identity under test.
        string[] libraries = Directory.GetFiles(candidateDirectory, "*.dll")
            .Concat(Directory.GetFiles(Path.Combine(profile, "core"), "*.dll"))
            .Concat(Directory.Exists(Path.Combine(profile, "plugins")) ? Directory.GetFiles(Path.Combine(profile, "plugins"), "*.dll", SearchOption.AllDirectories) : new string[0])
            .Where(p => Path.GetDirectoryName(p) == candidateDirectory ||
                        !(Path.GetFileName(p).Equals("LethalCCTV.dll", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(p).Equals("Y4NGZCore.dll", StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
        {
            string file = new AssemblyName(args.Name).Name + ".dll";
            Assembly loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => string.Equals(a.GetName().Name + ".dll", file, StringComparison.OrdinalIgnoreCase));
            if (loaded != null) return loaded;
            string found = libraries.FirstOrDefault(p => string.Equals(Path.GetFileName(p), file, StringComparison.OrdinalIgnoreCase));
            return found == null ? null : Assembly.LoadFrom(found);
        };
        _core = Assembly.LoadFrom(corePath);
        _cctv = Assembly.LoadFrom(cctvPath);
        Record("FIXTURE_ASSEMBLY " + _cctv.Location + " / " + _core.Location);

        Assembly bepinex = Assembly.Load("BepInEx");
        Type paths = bepinex.GetType("BepInEx.Paths", true);
        string configRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "../BepInEx"));
        MethodInfo setExecutablePath = paths.GetMethod("SetExecutablePath", All);
        setExecutablePath.Invoke(null, new object[] { Application.dataPath, configRoot, Path.GetDirectoryName(typeof(GameObject).Assembly.Location), new string[0] });
        string configDirectory = Path.Combine(configRoot, "config");
        Directory.CreateDirectory(configDirectory);

        var harmony = new Harmony("y4ngz.cctv.hdrp-fixture");
        Type logSource = bepinex.GetType("BepInEx.Logging.ManualLogSource", true);
        MethodInfo log = logSource.GetMethods(All).Single(m => m.Name == "Log" && m.GetParameters().Length == 2);
        harmony.Patch(log, postfix: new HarmonyMethod(typeof(CctvSquadPingHdrpChecks).GetMethod(nameof(LogPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
        // CSync's loader normally supplies this logger before a consumer registers its config.
        // Keep ConfigManager.Register real, including its config-sync prefab and entry population.
        Type configSyncPlugin = Assembly.Load("com.sigurd.csync").GetType("CSync.Plugin", true);
        PropertyInfo configLogger = configSyncPlugin.GetProperty("Logger",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Require(configLogger != null && configLogger.GetSetMethod(true) != null, "declared static CSync logger setter exists");
        configLogger.GetSetMethod(true).Invoke(null, new[] { Activator.CreateInstance(logSource, "CSync") });
        Set(_core.GetType("Y4NGZCore.Modules.ModuleDiagnostics", true), null, "WarningSink",
            new Action<string>(message => _driverErrors.Add("Module warning: " + message)));

        Type bootstrap = T("Y4NGZCompany.Bootstrap.SurveillanceBootstrap");
        Set(bootstrap, null, "Log", Activator.CreateInstance(logSource, "LethalCCTV"));
        // A fresh BepInEx config file: every entry is the shipped default.
        string configPath = Path.Combine(configDirectory, "LethalCCTV.fixture.cfg");
        if (File.Exists(configPath)) File.Delete(configPath);
        object configFile = Activator.CreateInstance(bepinex.GetType("BepInEx.Configuration.ConfigFile", true), configPath, true);
        Set(bootstrap, null, "Config", Activator.CreateInstance(T("Y4NGZCompany.ShipSystems.Surveillance.LethalCCTVConfig"), configFile));

        // The editor has no TMP Settings resource; the game ships one. Font-less text still lays out.
        Type tmpSettings = Type.GetType("TMPro.TMP_Settings, Unity.TextMeshPro", true);
        tmpSettings.GetField("s_Instance", All).SetValue(null, ScriptableObject.CreateInstance(tmpSettings));

        // Purchase state is the ship's unlockable list behind an ownership-session gate, so no cache can be seeded here.
        Type unlockable = T("Y4NGZCompany.ShipSystems.Surveillance.CCTVTerminalUnlockable");
        harmony.Patch(unlockable.GetMethod("IsPurchased", All, null, Type.EmptyTypes, null),
            prefix: new HarmonyMethod(typeof(CctvSquadPingHdrpChecks).GetMethod(nameof(PurchasedPrefix), BindingFlags.NonPublic | BindingFlags.Static)));
        Require((bool)Call(unlockable, null, "IsPurchased"), "CCTV terminal reads purchased");
        return harmony;
    }

    void BuildScene()
    {
        var volume = new GameObject("FixtureExposure").AddComponent<Volume>();
        volume.isGlobal = true;
        VolumeProfile volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        Exposure exposure = volumeProfile.Add<Exposure>(true);
        exposure.mode.Override(ExposureMode.Fixed);
        exposure.fixedExposure.Override(0f);
        volume.sharedProfile = volumeProfile;
        // Do not inherit the HDRP asset's default sky illumination into the controlled room.
        // The actual directional light below must provide its lighting and texture contrast.
        VisualEnvironment environmentSettings = volumeProfile.Add<VisualEnvironment>(true);
        environmentSettings.skyType.Override(0);

        var key = new GameObject("KeyLight").AddComponent<Light>();
        key.type = LightType.Directional;
        key.transform.rotation = Quaternion.Euler(25f, 10f, 0f);
        _keyLight = key.GetComponent<HDAdditionalLightData>() ?? key.gameObject.AddComponent<HDAdditionalLightData>();
        _keyLight.SetIntensity(3f, LightUnit.Lux);

        // Lit, textured, non-black room wall filling both views.
        var checker = new Texture2D(256, 256, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
        var texels = new Color32[256 * 256];
        for (int y = 0; y < 256; y++)
            for (int x = 0; x < 256; x++)
                texels[y * 256 + x] = ((x / 32 + y / 32) & 1) == 0 ? new Color32(90, 90, 90, 255) : new Color32(215, 215, 215, 255);
        checker.SetPixels32(texels);
        checker.Apply(false);
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "LitTexturedWall";
        wall.transform.position = new Vector3(0f, 0f, 10f);
        wall.transform.localScale = new Vector3(40f, 28f, 0.2f);
        wall.GetComponent<Renderer>().sharedMaterial = LitMaterial(Color.white, checker);

        _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _target.name = "PingTarget";
        _target.transform.position = new Vector3(0f, 0f, 5f);
        _target.transform.localScale = Vector3.one * 1.2f;
        _target.GetComponent<Renderer>().sharedMaterial = LitMaterial(new Color(0.45f, 0.45f, 0.45f), null);

        // Ship monitor-wall stand-in at the path QuadMonitor and the display bindings look up.
        Transform environment = new GameObject("Environment").transform;
        Transform hangar = new GameObject("HangarShip").transform; hangar.SetParent(environment, false);
        hangar.position = new Vector3(0f, -200f, 0f);
        Transform models = new GameObject("ShipModels2b").transform; models.SetParent(hangar, false);
        Transform monitorWall = new GameObject("MonitorWall").transform; monitorWall.SetParent(models, false);
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "Cube.001"; cube.transform.SetParent(monitorWall, false);
        Shader unlit = Shader.Find("HDRP/Unlit");
        var bezel = LitMaterial(Color.gray, null); bezel.name = "MonitorBezel";
        var mapScreen = new Material(unlit) { name = "MapScreen" };
        var shipScreen = new Material(unlit) { name = "ShipScreen" };
        cube.GetComponent<MeshRenderer>().sharedMaterials = new[] { bezel, mapScreen, shipScreen };

        _gameplay = new GameObject("GameplayCamera").AddComponent<Camera>();
        _gameplay.transform.position = new Vector3(0.5f, 0f, 0f);
        _gameplay.fieldOfView = 60f; _gameplay.nearClipPlane = 0.1f; _gameplay.farClipPlane = 100f;
        _gameplayTarget = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32) { name = "FixtureGameplayRT" };
        _gameplay.targetTexture = _gameplayTarget;
        _gameplay.gameObject.AddComponent<HDAdditionalCameraData>();
    }

    static Material LitMaterial(Color color, Texture texture)
    {
        var material = new Material(Shader.Find("HDRP/Lit"));
        material.SetColor("_BaseColor", color);
        if (texture != null) material.SetTexture("_BaseColorMap", texture);
        material.SetFloat("_Smoothness", 0.2f);
        HDMaterial.ValidateMaterial(material);
        return material;
    }

    IEnumerator Scenario()
    {
        Type profile = T("Y4NGZCompany.ShipSystems.Rendering.CameraRenderProfile");
        Type bridge = T("Y4NGZCompany.ShipSystems.Surveillance.CctvOutlineEffectBridge");
        Type channel = T("Y4NGZCompany.ShipSystems.Surveillance.CctvOutlineChannel");
        // The outline module is Core's; the bridge that drives it and its channel stay in LethalCCTV.
        Type outlineEffect = _core.GetType("Y4NGZCompany.ShipSystems.Rendering.Outlines.OutlineEffect");
        Require(outlineEffect != null && bridge.Assembly == _cctv && channel.Assembly == _cctv,
            "OutlineEffect ships in Y4NGZCore.dll; CctvOutlineEffectBridge and CctvOutlineChannel in LethalCCTV.dll");
        Type quadMonitor = T("Y4NGZCompany.ShipSystems.Surveillance.QuadMonitor");
        Type assignment = T("Y4NGZCompany.Facility.Cameras.QuadCameraAssignment");
        Type cctvCamera = T("Y4NGZCompany.Facility.Cameras.CCTVCamera");
        Type display = T("Y4NGZCompany.ShipSystems.Surveillance.CCTVVanillaMonitorDisplay");
        Type focus = T("Y4NGZCompany.ShipSystems.Surveillance.MonitorFocus");
        Type scheduler = T("Y4NGZCompany.ShipSystems.Surveillance.CctvRenderScheduler");
        Type renderClient = T("Y4NGZCompany.ShipSystems.Surveillance.CctvRenderClient");
        Type leaseType = T("Y4NGZCompany.ShipSystems.Rendering.CameraRenderLease");
        object hostile = Enum.ToObject(channel, 0);

        // Subscribed before NightVisionBaker so it runs first on the same camera: while the fixture's
        // black overlay lease is live, the feed's raw frame is black, the blacked-out image FeedGuard catches.
        RenderPipelineManager.endCameraRendering += PaintBlackWhileLeased;
        RenderPipelineManager.beginCameraRendering += CountRender;

        // Exercise the real spawn/despawn registry boundary before production's one-time bootstrap.
        CctvTargetRegistryChecks.Run(_cctv, Check);
        _prepareSquadCamera = (Action<Camera>)Delegate.CreateDelegate(typeof(Action<Camera>),
            bridge.GetMethod("PrepareSquadCamera", All, null, new[] { typeof(Camera) }, null));
        Call(quadMonitor, null, "Spawn");
        var displayTargets = (RenderTexture[])Get(quadMonitor, null, "QuadRTs");
        Require(displayTargets != null && displayTargets[0] != null, "QuadMonitor.Spawn allocated the display RTs");
        bool rawPath = Arg("-feedPath") == "raw";
        Record("FIXTURE_MODE " + (rawPath ? "raw feed path (no night-vision bundle beside the DLL)" : "baked feed path (NightVisionBaker)"));
        Require((bool)Get(T("Y4NGZCompany.ShipSystems.Surveillance.NightVisionBaker"), null, "IsActive") == !rawPath,
            "night-vision bake availability matches the selected fixture mode");

        var holderObject = new GameObject("LethalCCTVCamera_7_FixtureTile");
        _feed = holderObject.AddComponent<Camera>();
        _feed.enabled = false;
        _feed.nearClipPlane = 0.1f;
        // Supply the scene node as a compiled editor subclass. Production Start still discovers,
        // configures and owns it; do not skip the camera lifecycle or replace its behavior.
        var scanNode = new GameObject("LethalCCTV_CameraScanNode");
        scanNode.transform.SetParent(holderObject.transform, false);
        scanNode.AddComponent<FixtureScanNode>();
        Component holder = holderObject.AddComponent(cctvCamera);
        Set(cctvCamera, holder, "Cam", _feed);
        Set(cctvCamera, holder, "CameraIndex", 7);
        Call(cctvCamera, holder, "CaptureBaseline");
        Array cameras = Array.CreateInstance(cctvCamera, 1);
        cameras.SetValue(holder, 0);
        Call(assignment, null, "Assign", cameras);
        Require(ReferenceEquals(Call(assignment, null, "GetBoundCamera", 0), holder), "Assign bound the fixture camera to slot 0");
        Check((bool)Call(profile, null, "IsFeed", _feed), "bound CCTV camera carries the Feed profile");
        _rawFeed = _feed.targetTexture;
        Require(_rawFeed != null, "assigned feed camera has a source render target");

        Set(focus, null, "IsFocused", true);
        Call(display, null, "SetCctvModeActive", true, false);
        _tick = StaticAction(display, "Tick");
        _pump = StaticAction(scheduler, "Pump");
        _driving = true;

        // Lease contract on the built Core: a feed refuses settings leases.
        var denied = new object[] { _feed, FrameSettingsField.CustomPass, true, "fixture-custom-pass", null };
        bool granted = (bool)Call(profile, null, "TryAcquireFrameSetting", denied);
        Check(!granted && denied[4] == null, "Feed camera refuses a CustomPass settings lease");

        // No warm-up in raw mode: the first bound source is naturally dark, with a healthy ping.
        // This must not compare the display against CctvExposure's unmeasured 0.18 initializer.
        if (rawPath)
        {
            _keyLight.SetIntensity(0.001f, LightUnit.Lux);
            var coldFeed = new List<Sample>();
            object coldLease = null;
            int coldFirstFrame = -1;
            float coldRenderedSeconds = 0f, coldPreviousRender = -1f;
            // Arm before the very first source render, without an exposure sample or warm-up.
            // This lease outlives the bounded observation even if editor shader work stalls.
            Action<ScriptableRenderContext, Camera> beginCold = (context, camera) =>
            {
                if (camera != _feed || coldFirstFrame >= 0) return;
                coldFirstFrame = Time.frameCount;
                _pingActive = true; _pingIssuedAt = Time.unscaledTime;
                Check((bool)Call(bridge, null, "ShowSquadPing", _gameplay, _target, hostile, 30f),
                    "first-render dark-feed ping accepted");
                _prepareSquadCamera(_feed);
                coldLease = Call(profile, null, "NewestOverlay", _feed);
            };
            Action<ScriptableRenderContext, Camera> collectCold = (context, camera) =>
            {
                if (camera != _feed) return;
                coldFeed.Add(Measure(displayTargets[0], _feed));
                float now = Time.unscaledTime;
                if (coldPreviousRender >= 0f)
                    coldRenderedSeconds += Mathf.Clamp(now - coldPreviousRender, 0f, 0.25f);
                coldPreviousRender = now;
            };
            RenderPipelineManager.beginCameraRendering += beginCold;
            RenderPipelineManager.endCameraRendering += collectCold;
            float coldDeadline = Time.realtimeSinceStartup + 30f;
            try
            {
                while (coldRenderedSeconds < 0.8f)
                {
                    Require(Time.realtimeSinceStartup < coldDeadline, "cold feed completed its bounded first-source observation");
                    yield return null;
                }
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= beginCold;
                RenderPipelineManager.endCameraRendering -= collectCold;
            }
            Require(coldFeed.Count > 0, "newly bound dark feed rendered");
            float coldMaximum = coldFeed.Max(sample => sample.Background);
            Record("COLD_FEED firstRenderPing=true firstFrame=" + coldFirstFrame +
                " sourceRenders=" + coldFeed.Count + " renderedSeconds=" + coldRenderedSeconds.ToString("0.000") +
                " backgroundMax=" + coldMaximum.ToString("0.000000"));
            Check(coldMaximum < 0.02f, "first-render fixture background is genuinely dark");
            Check(coldLease != null && (bool)Get(leaseType, coldLease, "IsActive") && !(bool)Get(leaseType, coldLease, "IsRevoked"),
                "healthy first-render dark-feed ping retains its lease");
            Check(!GuardLogged(null), "unmeasured exposure initializer does not suppress a dark-feed ping");
            // The cleared halo fades for HaloFadeSeconds; the 3 s warm-up below outlasts it, so the baseline has no halo.
            _pingActive = false;
            Call(bridge, null, "ClearSquadPing", _target);
            Call(bridge, null, "ClearSquadCameras");
            _keyLight.SetIntensity(3f, LightUnit.Lux);
        }

        // Settle on completed source-render intervals, not editor startup wall time.
        yield return WarmFeed(3f);
        foreach (Light light in FindObjectsOfType<Light>())
            Record("FIXTURE_LIGHT name=" + light.name + " type=" + light.type + " intensity=" + light.intensity +
                " enabled=" + light.enabled + " color=" + light.color);
        Record("FIXTURE_LIGHT keyHdIntensity=" + _keyLight.intensity + " unit=" + _keyLight.lightUnit);
        RecordFloatPixels("raw-feed-baseline", _rawFeed);
        Dictionary<string, bool> feedSettings = Snapshot(_feed);
        Dictionary<string, bool> gameplaySettings = Snapshot(_gameplay);
        Check(!feedSettings["CustomPass"], "stripped feed keeps CustomPass off before the ping");

        var feedBaseline = new List<Sample>(); var gameplayBaseline = new List<Sample>();
        yield return Collect(displayTargets[0], _feed, feedBaseline, gameplayBaseline, 1.2f);
        Save(displayTargets[0], "feed-baseline.png"); Save(_gameplayTarget, "gameplay-baseline.png");

        // Squad ping exactly as CctvSquadPing.ReceiveResult/Tick drive it.
        _pingActive = true; _pingIssuedAt = Time.unscaledTime;
        Check((bool)Call(bridge, null, "ShowSquadPing", _gameplay, _target, hostile, 4f), "bridge accepts the squad ping");
        var feedPing = new List<Sample>(); var gameplayPing = new List<Sample>();
        object outlineLease = null;
        yield return Collect(displayTargets[0], _feed, feedPing, gameplayPing,
            Mathf.Max(0f, _pingIssuedAt + 4f - Time.unscaledTime), () =>
            {
                Save(displayTargets[0], "feed-ping.png"); Save(_gameplayTarget, "gameplay-ping.png");
                Sample heldFeed = Measure(displayTargets[0], _feed);
                int heldFloor = HaloPixelFloor(displayTargets[0], _feed);
                Check(heldFeed.Red >= heldFloor, "feed halo persists outside the source-render callback (" + heldFeed.Red + " near-band pixels, floor " + heldFloor + ")");
                Component feedEffect = _feed.GetComponent(outlineEffect);
                Check(feedEffect != null && (string)Get(feedEffect.GetType(), feedEffect, "LeaseName") == "cctv-outline",
                    "the feed's Core OutlineEffect carries the cctv-outline lease name");
                var mask = feedEffect != null ? (RenderTexture)Get(feedEffect.GetType(), feedEffect, "_mask") : null;
                Record("FIXTURE_MASK feed=" + (mask != null ? "present" : "missing"));
                if (mask != null)
                {
                    RecordFloatPixels("feed-outline-mask", mask);
                    Save(mask, "feed-outline-mask.png");
                }
                Dictionary<string, bool> feedDuringPing = Snapshot(_feed);
                Dictionary<string, bool> gameplayDuringPing = Snapshot(_gameplay);
                outlineLease = Call(profile, null, "NewestOverlay", _feed);
                Check(Same(feedSettings, feedDuringPing), "ping writes no frame setting on the stripped feed");
                Check(gameplayDuringPing["CustomPass"] && gameplayDuringPing["CustomPass.mask"], "gameplay camera holds a CustomPass lease during the ping");
                Check(outlineLease != null && (bool)Get(leaseType, outlineLease, "IsActive") && !(bool)Get(leaseType, outlineLease, "IsRevoked") &&
                    (string)Get(leaseType, outlineLease, "Effect") == "cctv-outline",
                    "feed outline is a live, unrevoked cctv-outline overlay lease (" + (outlineLease != null ? (string)Get(leaseType, outlineLease, "Effect") : "none") + ")");
            });
        Evaluate("feed", feedBaseline, feedPing, HaloPixelFloor(displayTargets[0], _feed));
        Evaluate("gameplay", gameplayBaseline, gameplayPing, HaloPixelFloor(_gameplayTarget, _gameplay));
        Check(!GuardLogged(null), "FeedGuard stayed quiet throughout the outline overlay");

        // Expiry, as CctvSquadPing.Tick expires a root. The halo's hold ended at _pingIssuedAt + 4 s; it fades for
        // HaloFadeSeconds, and a squad effect cleared during that fade stays on until the fade ends.
        _pingActive = false;
        Call(bridge, null, "ClearSquadPing", _target);
        Call(bridge, null, "ClearSquadCameras");
        var gameplayEffect = (Behaviour)_gameplay.GetComponent(outlineEffect);
        bool fading = Time.unscaledTime < _pingIssuedAt + 4f + HaloFadeSeconds;
        Check(gameplayEffect != null && gameplayEffect.enabled == fading,
            fading ? "the gameplay squad effect stays on while the expired halo fades" : "the gameplay squad effect goes off at the clear once the fade has ended");
        yield return WaitSeconds(0.5f);
        Check(gameplayEffect != null && !gameplayEffect.enabled, "the gameplay squad effect is off once the fade has ended");
        var feedAfter = new List<Sample>(); var gameplayAfter = new List<Sample>();
        yield return Collect(displayTargets[0], _feed, feedAfter, gameplayAfter, 0.6f);
        Check(feedAfter.Max(s => s.Red) <= 5 && gameplayAfter.Max(s => s.Red) <= 5,
            "outline gone after expiry (feed red max " + feedAfter.Max(s => s.Red) + ", gameplay " + gameplayAfter.Max(s => s.Red) + ")");
        Check(outlineLease == null || !(bool)Get(leaseType, outlineLease, "IsActive"), "feed outline overlay lease ended with the ping");
        Check(Same(feedSettings, Snapshot(_feed)), "feed frame settings unchanged after expiry");
        Check(Same(gameplaySettings, Snapshot(_gameplay)), "gameplay frame settings restored to their pre-ping baseline");

        // Frame budget: focused monitor with a ping held active for five seconds (re-pinged at expiry).
        Call(scheduler, null, "ResetStats");
        object leftClient = Enum.Parse(renderClient, "LeftCompositor"), rightClient = Enum.Parse(renderClient, "RightCompositor");
        long leftBefore = (long)Call(scheduler, null, "GetRenderCount", leftClient), rightBefore = (long)Call(scheduler, null, "GetRenderCount", rightClient);
        _manualFrame = -1; _manualInFrame = 0; _manualTotal = 0; _manualFrames = 0; _manualMaximum = 0;
        _manualCameras.Clear(); _feedAutoRenders = 0;
        _tickMs.Clear(); _pumpMs.Clear(); _pingMs.Clear();
        _pingActive = true; _pingIssuedAt = Time.unscaledTime;
        Call(bridge, null, "ShowSquadPing", _gameplay, _target, hostile, 4f);
        _timing = true;
        float windowStart = Time.unscaledTime; int frameStart = Time.frameCount;
        while (Time.unscaledTime < windowStart + 5f)
        {
            if (Time.unscaledTime >= _pingIssuedAt + 4f)
            {
                _pingIssuedAt = Time.unscaledTime;
                Call(bridge, null, "ShowSquadPing", _gameplay, _target, hostile, 4f);
            }
            yield return null;
        }
        _timing = false;
        int frames = Time.frameCount - frameStart;
        // The cleared halo fades for HaloFadeSeconds; the FeedGuard case below waits 1.5 s, well past it.
        _pingActive = false;
        Call(bridge, null, "ClearSquadPing", _target);
        Call(bridge, null, "ClearSquadCameras");
        int worstManual = _manualMaximum;
        int schedulerWorst = (int)Get(scheduler, null, "MaxRendersInOneFrame");
        long leftRenders = (long)Call(scheduler, null, "GetRenderCount", leftClient) - leftBefore;
        long rightRenders = (long)Call(scheduler, null, "GetRenderCount", rightClient) - rightBefore;
        Record("FRAME_BUDGET frames=" + frames + " seconds=5 manualRenders=" + _manualTotal +
               " framesWithManualRender=" + _manualFrames + " maxManualRendersPerFrame=" + worstManual +
               " schedulerMaxRendersPerFrame=" + schedulerWorst + " leftCompositor=" + leftRenders + " rightCompositor=" + rightRenders +
               " feedAutoRenders=" + _feedAutoRenders + " manualCameras=[" + string.Join(",", _manualCameras.Select(camera => camera.name).OrderBy(n => n)) + "]");
        Check(leftRenders > 0, "focused compositor actually rendered during the window (" + leftRenders + " left renders)");
        Check(worstManual <= 1, "at most one manual Camera.Render per Unity frame (observed max " + worstManual + ")");
        Check(schedulerWorst <= 1, "CctvRenderScheduler reports at most one render per frame (" + schedulerWorst + ")");
        ReportTiming("CCTVVanillaMonitorDisplay.Tick", _tickMs);
        ReportTiming("CctvRenderScheduler.Pump", _pumpMs);
        ReportTiming("SquadPing.PrepareSquadCamera", _pingMs);
        ReportTiming("Tick+Pump", _tickMs.Zip(_pumpMs, (a, b) => a + b).ToList());
        Record("TICK_TIMING baseline round2 CCTVVanillaMonitorDisplay.Tick avg=" + BaselineTickAverageMs.ToString("0.000") + "ms worst=" + BaselineTickWorstMs.ToString("0.00") +
               "ms (live game, renders inside Tick). Offline editor timing is not live FPS evidence.");

        // FeedGuard: a feed overlay that blacks the frame is revoked, logged once and stays suppressed.
        yield return WaitSeconds(1.5f);
        var feedPreGuard = new List<Sample>(); var unused = new List<Sample>();
        yield return Collect(displayTargets[0], _feed, feedPreGuard, unused, 0.6f);
        ResetGuardObservation("fixture-black-overlay");
        var begin = new object[] { _feed, "fixture-black-overlay", null };
        long armedAt = Stopwatch.GetTimestamp();
        Check((bool)Call(profile, null, "TryBeginOverlay", begin) && begin[2] != null, "fixture overlay lease granted on the feed");
        _blackLease = begin[2];
        int armedFrame = Time.frameCount;
        // Bound the observation, not the contract: the first two images may complete asynchronously.
        while (Time.frameCount < armedFrame + 90 && (bool)Get(leaseType, _blackLease, "IsActive")) yield return null;
        Save(displayTargets[0], "feed-guard.png");
        Check((bool)Get(leaseType, _blackLease, "IsRevoked"), "FeedGuard revoked the blacking overlay (after " + (Time.frameCount - armedFrame) + " frames)");
        yield return WaitSeconds(0.5f);
        CheckGuardObservation(armedFrame, armedAt);
        var again = new object[] { _feed, "fixture-black-overlay", null };
        Check(!(bool)Call(profile, null, "TryBeginOverlay", again) && again[2] == null, "revoked overlay effect stays suppressed on that feed");
        var other = new object[] { _feed, "fixture-other-overlay", null };
        bool otherGranted = (bool)Call(profile, null, "TryBeginOverlay", other);
        Check(otherGranted, "suppression is per effect: another overlay is still granted");
        if (otherGranted) Call(leaseType, other[2], "Dispose");
        yield return WaitSeconds(2f);
        var feedRecovered = new List<Sample>();
        yield return Collect(displayTargets[0], _feed, feedRecovered, unused, 0.6f);
        Save(displayTargets[0], "feed-recovered.png");
        float before = feedPreGuard.Average(s => s.Background), after = feedRecovered.Average(s => s.Background);
        Record("HDRP_LUMA feed-guard before=" + before.ToString("0.0000") + " recovered=" + after.ToString("0.0000"));
        Check(after >= before * 0.5f, "feed recovers after the revocation (" + after.ToString("0.000") + " vs " + before.ToString("0.000") + ")");

        // Real overlap and repeated high-water reuse, outside the performance window.
        // Each burst submits four test-owned renders without yielding to callbacks.
        HashSet<object> firstBurstCaptures = null, firstBurstResources = null;
        for (int burst = 0; burst < 2; burst++)
        {
            string suffix = burst == 0 ? "" : "-repeat";
            string priorEffect = "fixture-prior-healthy-overlay" + suffix;
            var priorOverlay = new object[] { _feed, priorEffect, null };
            Require((bool)Call(profile, null, "TryBeginOverlay", priorOverlay), "healthy prior overlay lease granted");
            object priorLease = priorOverlay[2];
            bool feedWasEnabled = _feed.enabled;
            int overlapArmedFrame = -1;
            long overlapArmedAt = 0;
            HashSet<object> captures = null;
            try
            {
                _feed.enabled = false;
                _blackLease = null;
                _feed.Render();
                _feed.Render();
                var guardStates = (IDictionary)Get(T("Y4NGZCompany.ShipSystems.Surveillance.NightVisionBaker"), null, "_agcBySlot");
                object guardState = guardStates[0];
                var samples = (IList)Get(guardState.GetType(), guardState, "GuardSamples");
                object priorFirst = samples[0], priorSecond = samples[1];
                Require((bool)Get(priorFirst.GetType(), priorFirst, "Pending") &&
                    (bool)Get(priorSecond.GetType(), priorSecond, "Pending") &&
                    ReferenceEquals(Get(priorFirst.GetType(), priorFirst, "Lease"), priorLease) &&
                    ReferenceEquals(Get(priorSecond.GetType(), priorSecond, "Lease"), priorLease),
                    "two real prior-image GPU readbacks remain in flight");

                ResetGuardObservation("fixture-replacement-black-overlay" + suffix);
                var replacement = new object[] { _feed, _guardEffect, null };
                overlapArmedAt = Stopwatch.GetTimestamp();
                Require((bool)Call(profile, null, "TryBeginOverlay", replacement), "replacement overlay lease granted");
                _blackLease = replacement[2];
                overlapArmedFrame = Time.frameCount;
                _feed.Render();
                _feed.Render();
                Check(ReferenceEquals(Get(priorFirst.GetType(), priorFirst, "Lease"), priorLease) &&
                    ReferenceEquals(Get(priorSecond.GetType(), priorSecond, "Lease"), priorLease),
                    "new images preserve the in-flight prior images' original lease association");

                captures = new HashSet<object> { priorFirst, priorSecond };
                foreach (object capture in samples) captures.Add(capture);
                Require(captures.Count == 4, "overlap reaches four distinct real captures");
                var resources = new HashSet<object>();
                foreach (object capture in captures)
                {
                    Require((bool)Get(capture.GetType(), capture, "Pending"), "all four actual readbacks remain pending");
                    resources.Add(Get(capture.GetType(), capture, "Meter"));
                    resources.Add(Get(capture.GetType(), capture, "Luminance"));
                    resources.Add(Get(capture.GetType(), capture, "Completed"));
                }
                Require(resources.Count == 12 && !resources.Contains(null),
                    "four captures own distinct meters, callbacks and luminance buffers");
                if (burst == 0)
                {
                    firstBurstCaptures = captures;
                    firstBurstResources = resources;
                }
                else
                {
                    int reusedCaptures = 0, reusedResources = 0;
                    foreach (object capture in captures) if (firstBurstCaptures.Contains(capture)) reusedCaptures++;
                    foreach (object resource in resources) if (firstBurstResources.Contains(resource)) reusedResources++;
                    Record($"FEED_GUARD_REUSE concurrentCaptures={captures.Count} retainedCaptures={samples.Count} " +
                        $"reusedCaptures={reusedCaptures}/4 reusedResources={reusedResources}/12");
                    Check(firstBurstCaptures.SetEquals(captures) && firstBurstResources.SetEquals(resources),
                        "repeated four-readback overlap reuses every capture, meter, callback and luminance buffer");
                }
            }
            finally
            {
                _feed.enabled = feedWasEnabled;
            }
            while (Time.frameCount < overlapArmedFrame + 90 && (bool)Get(leaseType, _blackLease, "IsActive")) yield return null;
            Check((bool)Get(leaseType, _blackLease, "IsRevoked"), "replacement black overlay is revoked despite two older pending images");
            yield return WaitSeconds(0.5f);
            CheckGuardObservation(overlapArmedFrame, overlapArmedAt);
            Check((bool)Get(leaseType, priorLease, "IsActive") && !(bool)Get(leaseType, priorLease, "IsRevoked") &&
                GuardCount(priorEffect) == 0, "older healthy images do not revoke either lease incorrectly");
            foreach (object capture in captures)
                Require(!(bool)Get(capture.GetType(), capture, "Pending"), "burst readbacks complete before the next overlap");
            Call(leaseType, priorLease, "Dispose");
            Call(leaseType, _blackLease, "Dispose");
            _blackLease = null;
            if (burst == 0) yield return WarmFeed(3f);
        }

        RenderPipelineManager.endCameraRendering -= PaintBlackWhileLeased;
        RenderPipelineManager.beginCameraRendering -= CountRender;
        // While Tick and Pump still drive the feed, so the feed and the gameplay camera both render.
        yield return ObjectiveHintHostChecks.Run(_core, _cctv, _gameplay, _gameplayTarget, _feed, displayTargets[0],
            _target.GetComponent<Renderer>(), TargetBox, HaloPixelFloor, Read, Save, Check, Record);
        _driving = false;
        yield return CctvRenderSchedulerChecks.Run(_cctv, _feed, Check, Record);
        yield return CctvRenderSchedulerChecks.RunUnobserved(_cctv, _feed, _tick, Check, Record);
    }

    void ResetGuardObservation(string effect)
    {
        _guardEffect = effect;
        _guardLogPrefix = "[LethalCCTV][FeedGuard] effect=" + effect + " ";
        _guardRecord = null;
        _guardCompletionFrame = -1;
        _guardCompletionTicks = 0;
        _firstGuardSourceFrames.Clear();
    }

    void CheckGuardObservation(int armedFrame, long armedAt)
    {
        int sampleFrame = GuardField("sampleFrame"), image = GuardField("render");
        double delayMs = _guardCompletionTicks > 0
            ? (_guardCompletionTicks - armedAt) * 1000.0 / Stopwatch.Frequency : double.NaN;
        Record("FEED_GUARD_TIMING effect=" + _guardEffect + " armedFrame=" + armedFrame +
            " sourceFrames=[" + string.Join(",", _firstGuardSourceFrames) + "] sampleFrame=" + sampleFrame +
            " sourceImage=" + image + " completionFrame=" + _guardCompletionFrame +
            " completionDelayUnityFrames=" + (_guardCompletionFrame - armedFrame) +
            " requestToWarningMs=" + delayMs.ToString("0.000"));
        Check(image >= 1 && image <= 2 && _firstGuardSourceFrames.Count >= image &&
            sampleFrame == _firstGuardSourceFrames[image - 1] && GuardField("startFrame") == armedFrame &&
            _guardCompletionFrame >= sampleFrame && _guardCompletionTicks >= armedAt,
            _guardEffect + " revocation belongs to one of that lease's first two newly rendered images");
        Check(GuardCount(_guardEffect) == 1, _guardEffect + " revocation logs exactly once (" + GuardCount(_guardEffect) + ")");
    }

    static int GuardField(string name)
    {
        var match = System.Text.RegularExpressions.Regex.Match(_guardRecord ?? string.Empty, @"\b" + name + @"=(\d+)");
        return match.Success ? int.Parse(match.Groups[1].Value) : -1;
    }

    void LateUpdate()
    {
        if (!_driving) return;
        long started = Stopwatch.GetTimestamp();
        try { _tick(); } catch (Exception ex) { _driverErrors.Add("Tick: " + ex); }
        long ticked = Stopwatch.GetTimestamp();
        if (_pingActive)
        {
            // CctvSquadPing.Tick's per-frame re-assert for an active root.
            try
            {
                _prepareSquadCamera(_gameplay);
                _prepareSquadCamera(_feed);
            }
            catch (Exception ex) { _driverErrors.Add("PrepareSquadCamera: " + ex); }
        }
        long pinged = Stopwatch.GetTimestamp();
        try { _pump(); } catch (Exception ex) { _driverErrors.Add("Pump: " + ex); }
        long pumped = Stopwatch.GetTimestamp();
        if (_timing)
        {
            _tickMs.Add((ticked - started) * 1000.0 / Stopwatch.Frequency);
            _pingMs.Add((pinged - ticked) * 1000.0 / Stopwatch.Frequency);
            _pumpMs.Add((pumped - pinged) * 1000.0 / Stopwatch.Frequency);
        }
    }

    void CountRender(ScriptableRenderContext context, Camera camera)
    {
        if (!_timing || camera == null) return;
        if (!camera.enabled)
        {
            int frame = Time.frameCount;
            if (_manualFrame != frame)
            {
                _manualFrame = frame;
                _manualInFrame = 0;
                _manualFrames++;
            }
            _manualInFrame++;
            _manualTotal++;
            _manualMaximum = Math.Max(_manualMaximum, _manualInFrame);
            if (!_manualCameras.Contains(camera)) _manualCameras.Add(camera);
        }
        else if (camera == _feed) _feedAutoRenders++;
    }

    void PaintBlackWhileLeased(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera != _feed || _blackLease == null || _rawFeed == null) return;
        if (!(bool)_blackLease.GetType().GetProperty("IsActive", All).GetValue(_blackLease)) return;
        if (_firstGuardSourceFrames.Count < 2) _firstGuardSourceFrames.Add(Time.frameCount);
        Graphics.Blit(Texture2D.blackTexture, _rawFeed);
    }

    struct Sample { public float Background; public float Texture; public int Red; }

    IEnumerator Collect(RenderTexture feedDisplay, Camera feedCamera, List<Sample> feed, List<Sample> gameplay, float seconds, Action duringCollection = null)
    {
        // Observe source completion, then read the held display on the next coroutine
        // step, outside rendering. Reading inside endCameraRendering can see an
        // overlay that HDRP overwrites before the monitor can consume it.
        bool feedRendered = false, gameplayRendered = false;
        Action<ScriptableRenderContext, Camera> sample = (context, camera) =>
        {
            if (camera == feedCamera) feedRendered = true;
            if (camera == _gameplay) gameplayRendered = true;
        };
        RenderPipelineManager.endCameraRendering += sample;
        try
        {
            float end = Time.unscaledTime + seconds;
            float middle = Time.unscaledTime + seconds * 0.5f;
            while (true)
            {
                if (feedRendered)
                {
                    feed.Add(Measure(feedDisplay, feedCamera));
                    feedRendered = false;
                }
                if (gameplayRendered)
                {
                    gameplay.Add(Measure(_gameplayTarget, _gameplay));
                    gameplayRendered = false;
                }
                if (Time.unscaledTime >= end) break;
                if (duringCollection != null && Time.unscaledTime >= middle && feed.Count > 0 && gameplay.Count > 0)
                {
                    duringCollection();
                    duringCollection = null;
                }
                yield return null;
            }
            Require(duringCollection == null, "collection midpoint reached with both source cameras");
        }
        finally
        {
            RenderPipelineManager.endCameraRendering -= sample;
        }
    }

    Sample Measure(RenderTexture texture, Camera camera)
    {
        Color32[] pixels = Read(texture);
        int width = texture.width, height = texture.height;
        Rect region = TargetRegion(camera);
        // The bake may present the frame vertically flipped; the target region and its mirror are both
        // excluded from the background and both searched for outline pixels.
        Rect mirror = new Rect(region.xMin, 1f - region.yMax, region.width, region.height);
        double sum = 0, sumSquares = 0; int count = 0, red = 0;
        for (int y = 0; y < height; y++)
        {
            float v = (y + 0.5f) / height;
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width;
                Color32 p = pixels[y * width + x];
                bool near = region.Contains(new Vector2(u, v)) || mirror.Contains(new Vector2(u, v));
                if (near)
                {
                    if (p.r - Math.Max(p.g, p.b) >= HaloRedExcess) red++;
                    continue;
                }
                double luma = (0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b) / 255.0;
                sum += luma; sumSquares += luma * luma; count++;
            }
        }
        double mean = count > 0 ? sum / count : 0;
        double deviation = count > 0 ? Math.Sqrt(Math.Max(0, sumSquares / count - mean * mean)) : 0;
        return new Sample { Background = (float)mean, Texture = (float)deviation, Red = red };
    }

    Rect TargetRegion(Camera camera)
    {
        Rect box = TargetBox(camera);
        const float margin = 0.08f;
        return Rect.MinMaxRect(box.xMin - margin, box.yMin - margin, box.xMax + margin, box.yMax + margin);
    }

    // The target's bounds projected into the camera's viewport.
    Rect TargetBox(Camera camera)
    {
        Bounds bounds = _target.GetComponent<Renderer>().bounds;
        float minX = 1, minY = 1, maxX = 0, maxY = 0;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            Vector3 viewport = camera.WorldToViewportPoint(corner);
            minX = Mathf.Min(minX, viewport.x); maxX = Mathf.Max(maxX, viewport.x);
            minY = Mathf.Min(minY, viewport.y); maxY = Mathf.Max(maxY, viewport.y);
        }
        return Rect.MinMaxRect(minX, minY, maxX, maxY);
    }

    // The fewest near-band pixels a frame of the texture must show: a quarter of the near ring around the
    // target's projected box (its perimeter in texture pixels times the near radius docs/CCTV_OPERATIONS.md "Outline
    // effect" gives for this height, 2 px at 520 rows, rounded, 1 to 4), never below 30. The box over-states the
    // silhouette and the bake warps it, hence only a quarter.
    int HaloPixelFloor(RenderTexture texture, Camera camera)
    {
        Rect box = TargetBox(camera);
        float width = (Mathf.Clamp01(box.xMax) - Mathf.Clamp01(box.xMin)) * texture.width;
        float height = (Mathf.Clamp01(box.yMax) - Mathf.Clamp01(box.yMin)) * texture.height;
        int near = Mathf.Clamp((int)Math.Floor(2.0 * texture.height / 520.0 + 0.5), 1, 4);
        return Mathf.Max(30, (int)(0.25f * 2f * (width + height) * near));
    }

    static Color32[] Read(RenderTexture texture)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = texture;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        image.Apply(false);
        RenderTexture.active = previous;
        Color32[] pixels = image.GetPixels32();
        UnityEngine.Object.Destroy(image);
        return pixels;
    }

    void Save(RenderTexture texture, string name)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = texture;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        image.Apply(false);
        RenderTexture.active = previous;
        File.WriteAllBytes(Path.Combine(_output, name), image.EncodeToPNG());
        UnityEngine.Object.Destroy(image);
    }

    // Diagnostic readback outside the timed window. Keep HDR values instead of hiding clipping
    // in the byte-format screenshots; this also distinguishes an empty mask from a failed composite.
    void RecordFloatPixels(string name, RenderTexture texture)
    {
        RenderTexture previous = RenderTexture.active;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGBAFloat, false, true);
        Color[] pixels;
        try
        {
            RenderTexture.active = texture;
            image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            image.Apply(false);
            pixels = image.GetPixels();
        }
        finally
        {
            RenderTexture.active = previous;
            UnityEngine.Object.Destroy(image);
        }
        double luminance = 0;
        float peak = 0;
        int colored = 0;
        foreach (Color pixel in pixels)
        {
            luminance += 0.2126 * pixel.r + 0.7152 * pixel.g + 0.0722 * pixel.b;
            float maximum = Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
            peak = Mathf.Max(peak, maximum);
            if (maximum > 0.01f) colored++;
        }
        Record("FIXTURE_PIXELS name=" + name + " format=" + texture.format +
            " meanLuma=" + (luminance / pixels.Length).ToString("0.0000") +
            " peak=" + peak.ToString("0.0000") + " colored=" + colored + "/" + pixels.Length);
    }

    void Evaluate(string name, List<Sample> baseline, List<Sample> ping, int floor)
    {
        float baseLuma = baseline.Average(s => s.Background), pingLuma = ping.Average(s => s.Background);
        float texture = baseline.Average(s => s.Texture);
        float minPingRatio = ping.Min(s => s.Background) / baseLuma;
        float maxPingRatio = ping.Max(s => s.Background) / baseLuma;
        int baseRed = baseline.Max(s => s.Red);
        int outlined = ping.Count(s => s.Red >= floor);
        float minBaseline = float.PositiveInfinity, maxBaseline = 0f, minTexture = float.PositiveInfinity;
        foreach (Sample sample in baseline)
        {
            minBaseline = Mathf.Min(minBaseline, sample.Background);
            maxBaseline = Mathf.Max(maxBaseline, sample.Background);
            minTexture = Mathf.Min(minTexture, sample.Texture);
        }
        Record("HDRP_LUMA " + name + " baseline=" + baseLuma.ToString("0.0000") + " ping=" + pingLuma.ToString("0.0000") +
               " ratio=" + (baseLuma > 0 ? pingLuma / baseLuma : 0).ToString("0.000") +
               " frameRatioRange=" + minPingRatio.ToString("0.000") + ".." + maxPingRatio.ToString("0.000") +
               " textureStdDev=" + texture.ToString("0.0000") +
               " samples=" + baseline.Count + "/" + ping.Count +
               " baselineRange=" + minBaseline.ToString("0.0000") + ".." + maxBaseline.ToString("0.0000") +
               " baselineMinTexture=" + minTexture.ToString("0.0000"));
        Record("HDRP_OUTLINE_PIXELS " + name + " baselineMax=" + baseRed + " pingMin=" + ping.Min(s => s.Red) + " pingMax=" + ping.Max(s => s.Red) +
               " floor=" + floor + " framesWithOutline=" + outlined + "/" + ping.Count);
        Check(baseline.All(s => s.Background > 0.04f && s.Texture > 0.01f),
            name + " every baseline source render is lit, textured and not black");
        Check(baseLuma > 0f && minPingRatio >= 0.90f && maxPingRatio <= 1.10f,
            name + " every ping source render, including the first two, stays within +/-10% background luminance");
        Check(baseRed <= 5, name + " has no outline pixels before the ping");
        Check(outlined * 2 >= ping.Count, name + " shows the halo's near band (at least " + floor + " pixels) in at least half the ping frames");
    }

    void ReportTiming(string name, List<double> samples)
    {
        if (samples.Count == 0) { Record("TICK_TIMING " + name + " samples=0"); return; }
        List<double> sorted = samples.OrderBy(v => v).ToList();
        double p95 = sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * 0.95) - 1)];
        Record("TICK_TIMING " + name + " frames=" + samples.Count + " avg=" + samples.Average().ToString("0.000") + "ms p95=" + p95.ToString("0.000") +
               "ms worst=" + sorted[sorted.Count - 1].ToString("0.000") + "ms");
    }

    static Dictionary<string, bool> Snapshot(Camera camera)
    {
        var data = camera.GetComponent<HDAdditionalCameraData>();
        var snapshot = new Dictionary<string, bool>();
        if (data == null) return snapshot;
        snapshot["customRenderingSettings"] = data.customRenderingSettings;
        foreach (FrameSettingsField field in Enum.GetValues(typeof(FrameSettingsField)))
        {
            int index = (int)field;
            if (index < 0 || index >= 128) continue;
            string name = field.ToString();
            snapshot[name] = data.renderingPathCustomFrameSettings.IsEnabled(field);
            snapshot[name + ".mask"] = data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)index];
        }
        return snapshot;
    }

    static bool Same(Dictionary<string, bool> a, Dictionary<string, bool> b) => a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out bool value) && value == pair.Value);

    static int GuardCount(string effect)
    {
        lock (CapturedLog) return CapturedLog.Count(line => line.Contains("[LethalCCTV][FeedGuard]") && (effect == null || line.Contains("effect=" + effect)));
    }

    static bool GuardLogged(string effect) => GuardCount(effect) > 0;

    IEnumerator WarmFeed(float seconds)
    {
        float renderedSeconds = 0f, previousRender = -1f;
        int renders = 0, firstFrame = -1;
        Action<ScriptableRenderContext, Camera> observe = (context, camera) =>
        {
            if (camera != _feed) return;
            float now = Time.unscaledTime;
            // AGC caps each render's integration step at 0.25s. Import/shader stalls must not
            // masquerade as several seconds of exposure convergence, or as any first render.
            if (previousRender >= 0f) renderedSeconds += Mathf.Clamp(now - previousRender, 0f, 0.25f);
            else firstFrame = Time.frameCount;
            previousRender = now;
            renders++;
        };
        RenderPipelineManager.endCameraRendering += observe;
        float deadline = Time.realtimeSinceStartup + 30f;
        try
        {
            while (renderedSeconds < seconds)
            {
                if (Time.realtimeSinceStartup >= deadline)
                    Require(false, "feed completed its bounded rendered-time warm-up (" + WarmFeedState(renders, renderedSeconds) + ")");
                yield return null;
            }
        }
        finally
        {
            RenderPipelineManager.endCameraRendering -= observe;
        }
        Record("FIXTURE_WARMUP sourceRenders=" + renders + " firstFrame=" + firstFrame +
            " completedFrame=" + Time.frameCount + " renderedSeconds=" + renderedSeconds.ToString("0.000"));
    }

    // What the feed's render path looked like when the warm-up timed out.
    string WarmFeedState(int renders, float renderedSeconds)
    {
        Type focus = T("Y4NGZCompany.ShipSystems.Surveillance.MonitorFocus");
        Type display = T("Y4NGZCompany.ShipSystems.Surveillance.CCTVVanillaMonitorDisplay");
        Type throttleType = T("Y4NGZCompany.Facility.Cameras.CCTVCameraThrottle");
        var throttle = (Behaviour)_feed.GetComponent(throttleType);
        return "renders=" + renders + " renderedSeconds=" + renderedSeconds.ToString("0.000") + " frame=" + Time.frameCount +
            " feedEnabled=" + _feed.enabled + " feedActive=" + _feed.gameObject.activeInHierarchy +
            " target=" + (_feed.targetTexture != null ? _feed.targetTexture.name : "none") +
            " throttle=" + (throttle == null ? "none" : throttle.enabled + " active=" + Get(throttleType, throttle, "_activeInterval") +
                " elapsed=" + Get(throttleType, throttle, "_elapsed") + " slot=" + Get(throttleType, throttle, "_slot")) +
            " focused=" + Get(focus, null, "IsFocused") + " facility=" + Get(focus, null, "IsFacilityFeedActive") +
            " activeSlot=" + Get(focus, null, "ActiveSlot") + " cctvMode=" + Get(display, null, "IsCctvModeActive") +
            " deltaTime=" + Time.deltaTime.ToString("0.0000");
    }

    static IEnumerator WaitSeconds(float seconds)
    {
        float end = Time.unscaledTime + seconds;
        while (Time.unscaledTime < end) yield return null;
    }
}
