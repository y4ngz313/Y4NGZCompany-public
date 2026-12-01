using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

// Two measurement layers over the candidate LethalCCTV/Y4NGZCore assemblies, both Harmony prefix + finalizer:
//
// Frame buckets (every pass): every Unity message (Awake/Start/Update/LateUpdate/FixedUpdate/OnEnable/OnDisable/
// OnDestroy) of every MonoBehaviour and every IEnumerator-returning iterator's MoveNext in those assemblies, plus
// three explicit entries, every overload of each (DungeonCameraSpawner.OnDungeonFinished, InteriorSupportSpawner.UpdateRuntime,
// InteriorAlarmSpawner.SpawnForRegisteredCameras). Time is charged EXCLUSIVELY to the innermost open
// entry's bucket, per Time.frameCount. A nested entry keeps its parent's bucket unless it is itself an alarm or
// support entry, so the alarm pass started inside the CamerasReady follow-up counts as alarm, and CCTV components
// built by the support pass count as support. The deferred alarm pass (InteriorAlarmSpawner's teleport wait and its
// sliced routine, stepped by the InteriorAlarmSpawnRunner coroutine frames later) is InteriorAlarmSpawner iterators,
// so it is alarm too.
//
// Steps (steps pass only): inclusive time and call count per named production method, outermost call only.
// A compiled iterator step is timed on its state machine's MoveNext, a plain method per call, so a step that stopped
// being an iterator (DungeonCameraSpawner.RunSpawnPipeline, #1283) is timed in either build. A name that no longer
// resolves is reported MISSING.
// A gated step (e.g. Object.Instantiate inside InteriorSupportSpawner.SpawnFixture) counts only the calls made
// while its gate step is open.
internal static class SpawnInstrumentation
{
    internal const int Camera = 0, Alarm = 1, Support = 2;
    internal static readonly string[] BucketNames = { "camera", "alarm", "support" };
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;
    static readonly string[] UnityMessages = { "Awake", "Start", "Update", "LateUpdate", "FixedUpdate", "OnEnable", "OnDisable", "OnDestroy" };

    internal static bool Recording;
    static readonly int[] Open = new int[2048];
    static int _depth;
    static long _last;
    static int _frame = -1;
    static readonly double[] Current = new double[3];
    internal static readonly SortedDictionary<int, double[]> Frames = new SortedDictionary<int, double[]>();
    internal static int PatchedEntries;
    internal static readonly List<string> PatchFailures = new List<string>();

    static void Charge(long now)
    {
        int frame = Time.frameCount;
        if (frame != _frame) Flush(frame);
        if (_depth > 0 && Recording) Current[Open[Math.Min(_depth, Open.Length) - 1]] += (now - _last) * TicksToMs;
    }

    internal static void Flush(int next)
    {
        if (_frame >= 0 && (Current[0] > 0 || Current[1] > 0 || Current[2] > 0))
        {
            if (!Frames.TryGetValue(_frame, out double[] row)) Frames[_frame] = row = new double[3];
            for (int i = 0; i < 3; i++) row[i] += Current[i];
        }
        Current[0] = Current[1] = Current[2] = 0;
        _frame = next;
    }

    static void Enter(int own)
    {
        long now = Stopwatch.GetTimestamp();
        Charge(now);
        int bucket = own == Camera && _depth > 0 ? Open[Math.Min(_depth, Open.Length) - 1] : own;
        if (_depth < Open.Length) Open[_depth] = bucket;
        _depth++;
        _last = now;
    }

    public static void CameraPrefix() => Enter(Camera);
    public static void AlarmPrefix() => Enter(Alarm);
    public static void SupportPrefix() => Enter(Support);

    public static void ExitFinalizer()
    {
        long now = Stopwatch.GetTimestamp();
        Charge(now);
        if (_depth > 0) _depth--;
        _last = now;
    }

    internal static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t != null); }
    }

    static int BucketOf(Type type)
    {
        Type outer = type;
        while (outer.DeclaringType != null) outer = outer.DeclaringType;
        string name = outer.Name, ns = outer.Namespace ?? string.Empty;
        if (name.StartsWith("InteriorAlarm", StringComparison.Ordinal) || name.StartsWith("FireExitLightBar", StringComparison.Ordinal))
            return Alarm;
        if (name.Contains("InteriorSupport") || name.StartsWith("CctvSupport", StringComparison.Ordinal) ||
            name.StartsWith("Mainframe", StringComparison.Ordinal) || ns.StartsWith("Y4NGZCompany.Facility.Mainframe", StringComparison.Ordinal) ||
            ns.StartsWith("Y4NGZCompany.Facility.Stash", StringComparison.Ordinal) || ns == "Y4NGZCompany.Facility.Interior")
            return Support;
        return Camera;
    }

    internal static MethodInfo IteratorMoveNext(MethodInfo method)
    {
        Type machine = method.GetCustomAttribute<IteratorStateMachineAttribute>()?.StateMachineType;
        if (machine == null || machine.ContainsGenericParameters) return null;
        return machine.GetMethod("MoveNext", All | BindingFlags.DeclaredOnly);
    }

    internal static void PatchFrameBuckets(Harmony harmony, Assembly[] assemblies, IEnumerable<KeyValuePair<MethodBase, int>> explicitEntries)
    {
        var targets = new Dictionary<MethodBase, int>();
        foreach (Assembly assembly in assemblies)
        foreach (Type type in TypesOf(assembly))
        {
            try
            {
                if (type.ContainsGenericParameters) continue;
                int bucket = BucketOf(type);
                bool behaviour = typeof(MonoBehaviour).IsAssignableFrom(type);
                foreach (MethodInfo method in type.GetMethods(All | BindingFlags.DeclaredOnly))
                {
                    if (method.IsAbstract || method.ContainsGenericParameters) continue;
                    if (behaviour && Array.IndexOf(UnityMessages, method.Name) >= 0 && method.GetParameters().Length == 0 && method.GetMethodBody() != null)
                        targets[method] = bucket;
                    if (method.ReturnType == typeof(IEnumerator))
                    {
                        MethodInfo moveNext = IteratorMoveNext(method);
                        if (moveNext != null) targets[moveNext] = bucket;
                    }
                }
            }
            catch (Exception ex) { PatchFailures.Add(type.FullName + ": " + ex.GetType().Name + " " + ex.Message); }
        }
        foreach (KeyValuePair<MethodBase, int> entry in explicitEntries)
            if (entry.Key != null) targets[entry.Key] = entry.Value;

        var prefixes = new[]
        {
            new HarmonyMethod(typeof(SpawnInstrumentation).GetMethod(nameof(CameraPrefix), All)),
            new HarmonyMethod(typeof(SpawnInstrumentation).GetMethod(nameof(AlarmPrefix), All)),
            new HarmonyMethod(typeof(SpawnInstrumentation).GetMethod(nameof(SupportPrefix), All)),
        };
        var finalizer = new HarmonyMethod(typeof(SpawnInstrumentation).GetMethod(nameof(ExitFinalizer), All));
        foreach (KeyValuePair<MethodBase, int> target in targets)
        {
            try { harmony.Patch(target.Key, prefix: prefixes[target.Value], finalizer: finalizer); PatchedEntries++; }
            catch (Exception ex) { PatchFailures.Add(target.Key.DeclaringType?.FullName + "." + target.Key.Name + ": " + ex.GetType().Name + " " + ex.Message); }
        }
    }

    // ---- steps ----
    internal sealed class Step
    {
        internal string Name;
        internal string Detail = string.Empty;
        internal bool Resolved;
        internal long Ticks, Calls, MaxTicks, Start;
        internal int Depth;
        internal Step Gate;
        internal double TotalMs => Ticks * TicksToMs;
        internal double MaxMs => MaxTicks * TicksToMs;
    }

    internal static readonly List<Step> Steps = new List<Step>();
    static readonly Dictionary<MethodBase, Step> StepByMethod = new Dictionary<MethodBase, Step>();

    public static void StepPrefix(MethodBase __originalMethod)
    {
        if (!Recording || !StepByMethod.TryGetValue(__originalMethod, out Step step)) return;
        if (step.Gate != null && step.Gate.Depth == 0) return;
        if (step.Depth++ == 0) step.Start = Stopwatch.GetTimestamp();
    }

    public static void StepFinalizer(MethodBase __originalMethod)
    {
        if (!StepByMethod.TryGetValue(__originalMethod, out Step step) || step.Depth == 0) return;
        if (--step.Depth != 0) return;
        long elapsed = Stopwatch.GetTimestamp() - step.Start;
        step.Ticks += elapsed;
        step.Calls++;
        if (elapsed > step.MaxTicks) step.MaxTicks = elapsed;
    }

    // name, type full name (a type is also found by its simple name if it moved namespace; an assembly-qualified
    // name resolves outside the candidates), method name, optional parameter type names ("" = any overload),
    // optional gate: the step only counts calls made while the named step is open.
    internal static readonly string[][] StepSpecs =
    {
        new[] { "CameraPlacementSafety.Prepare", "Y4NGZCompany.Facility.Cameras.Placement.CameraPlacementSafety", "Prepare" },
        new[] { "CameraPlacementSafety.PrepareFloor", "Y4NGZCompany.Facility.Cameras.Placement.CameraPlacementSafety", "PrepareFloor" },
        new[] { "CameraPlacementSafety.Raycast", "Y4NGZCompany.Facility.Cameras.Placement.CameraPlacementSafety", "Raycast" },
        new[] { "CameraPlacementSafety.HasPlayableView", "Y4NGZCompany.Facility.Cameras.Placement.CameraPlacementSafety", "HasPlayableView" },
        new[] { "CameraPlacementSafety.ValidateView", "Y4NGZCompany.Facility.Cameras.Placement.CameraPlacementSafety", "ValidateView" },
        new[] { "CameraPlacementSafety.TryEnvelope", "Y4NGZCompany.Facility.Cameras.Placement.CameraPlacementSafety", "TryEnvelope" },
        new[] { "SurfaceMount.Compute", "Y4NGZCompany.Facility.Cameras.Placement.SurfaceMount", "Compute" },
        // #1433: the resumable support search; MISSING on builds before it.
        new[] { "SurfaceMount.ComputeBudgeted", "Y4NGZCompany.Facility.Cameras.Placement.SurfaceMount", "ComputeBudgeted" },
        new[] { "SurfaceMount.TryEvaluateSafetyGates", "Y4NGZCompany.Facility.Cameras.Placement.SurfaceMount", "TryEvaluateSafetyGates" },
        new[] { "DungeonCameraSpawner.RunSpawnPipeline", "Y4NGZCompany.Facility.Cameras.DungeonCameraSpawner", "RunSpawnPipeline" },
        new[] { "DungeonCameraSpawner.RunSpawnPipelineSafe", "Y4NGZCompany.Facility.Cameras.DungeonCameraSpawner", "RunSpawnPipelineSafe" },
        new[] { "DungeonCameraSpawner.ComputeWorldAabbLocal", "Y4NGZCompany.Facility.Cameras.DungeonCameraSpawner", "ComputeWorldAabbLocal" },
        new[] { "DungeonCameraSpawner.InstantiateAtPose", "Y4NGZCompany.Facility.Cameras.DungeonCameraSpawner", "InstantiateAtPose" },
        new[] { "PlacementMask.Resolve", "Y4NGZCompany.Facility.Cameras.Placement.PlacementMask", "Resolve" },
        new[] { "PlacementMask.ResolveExpandedMountFallback", "Y4NGZCompany.Facility.Cameras.Placement.PlacementMask", "ResolveExpandedMountFallback" },
        new[] { "CCTVCameraVisual.LateUpdate", "Y4NGZCompany.Facility.Cameras.CCTVCameraVisual", "LateUpdate" },
        new[] { "CCTVCameraVisual.TryBuild", "Y4NGZCompany.Facility.Cameras.CCTVCameraVisual", "TryBuild" },
        new[] { "PhysicalCameraVisualLoader.TryLoad", "Y4NGZCompany.Facility.Cameras.PhysicalCameraVisualLoader", "TryLoad" },
        new[] { "CctvCameraSweepMotor.TickAll", "Y4NGZCompany.Facility.Cameras.CctvCameraSweepMotor", "TickAll" },
        new[] { "CctvDetectionIndicator.LateUpdate", "Y4NGZCompany.Facility.Cameras.CctvDetectionIndicator", "LateUpdate" },
        new[] { "SurveillanceBootstrap.LateUpdate", "Y4NGZCompany.Bootstrap.SurveillanceBootstrap", "LateUpdate" },
        new[] { "CctvSecurityCameraRegistry.RegisterCameras", "Y4NGZCompany.Facility.Security.CctvSecurityCameraRegistry", "RegisterCameras" },
        new[] { "InteriorAlarmSpawner.SpawnForRegisteredCameras", "Y4NGZCompany.Facility.Security.InteriorAlarmSpawner", "SpawnForRegisteredCameras" },
        new[] { "InteriorAlarmSpawner.SpawnForRegisteredCamerasRoutine", "Y4NGZCompany.Facility.Security.InteriorAlarmSpawner", "SpawnForRegisteredCamerasRoutine" },
        new[] { "InteriorAlarmSpawner.BuildEntranceDoorPositions", "Y4NGZCompany.Facility.Security.InteriorAlarmSpawner", "BuildEntranceDoorPositions" },
        new[] { "InteriorAlarmSpawner.TrySpawnForTile", "Y4NGZCompany.Facility.Security.InteriorAlarmSpawner", "TrySpawnForTile" },
        new[] { "InteriorAlarmSpawner.TrySpawnForNeighborTile", "Y4NGZCompany.Facility.Security.InteriorAlarmSpawner", "TrySpawnForNeighborTile" },
        new[] { "InteriorAlarmSpawner.SpawnExpansionAlarms", "Y4NGZCompany.Facility.Security.InteriorAlarmSpawner", "SpawnExpansionAlarms" },
        new[] { "InteriorSupportSpawner.UpdateRuntime", "Y4NGZCompany.Facility.Interior.InteriorSupportSpawner", "UpdateRuntime" },
        new[] { "InteriorSupportSpawner.SpawnForRoundRoutine", "Y4NGZCompany.Facility.Interior.InteriorSupportSpawner", "SpawnForRoundRoutine" },
        new[] { "InteriorSupportSpawner.EnsureCamerasCoverSupportPosesBudgeted", "Y4NGZCompany.Facility.Interior.InteriorSupportSpawner", "EnsureCamerasCoverSupportPosesBudgeted" },
        new[] { "InteriorSupportSpawner.SpawnFixture", "Y4NGZCompany.Facility.Interior.InteriorSupportSpawner", "SpawnFixture" },
        new[] { "InteriorSupportSpawner.SpawnFixture/Instantiate", "UnityEngine.Object, UnityEngine.CoreModule", "Instantiate", "Object,Vector3,Quaternion", "InteriorSupportSpawner.SpawnFixture" },
        new[] { "MainframeScreenController.EnsureInitialized", "Y4NGZCompany.ShipSystems.Surveillance.MainframeScreenController", "EnsureInitialized" },
        new[] { "MainframeAudio.Awake", "Y4NGZCompany.ShipSystems.Surveillance.MainframeAudio", "Awake" },
        new[] { "MainframeLightFlicker.OnEnable", "Y4NGZCompany.Facility.Mainframe.MainframeLightFlicker", "OnEnable" },
        new[] { "InteriorSupportCameraInjector.InstantiateAtPose", "Y4NGZCompany.Facility.Cameras.InteriorSupportCameraInjector", "InstantiateAtPose" },
        new[] { "InteriorSupportCameraInjector.ChooseSupportCameraCandidateBudgeted", "Y4NGZCompany.Facility.Cameras.InteriorSupportCameraInjector", "ChooseSupportCameraCandidateBudgeted" },
        new[] { "InteriorPlacementService.TryBuildPlanBudgeted", "Y4NGZCompany.Facility.Interior.Placement.InteriorPlacementService", "TryBuildPlanBudgeted" },
    };

    internal static Type FindType(Assembly[] assemblies, string fullName)
    {
        foreach (Assembly assembly in assemblies)
        {
            Type exact = assembly.GetType(fullName, false);
            if (exact != null) return exact;
        }
        string simple = fullName.Substring(fullName.LastIndexOf('.') + 1);
        foreach (Assembly assembly in assemblies)
        {
            Type moved = TypesOf(assembly).FirstOrDefault(t => t.Name == simple && t.DeclaringType == null);
            if (moved != null) return moved;
        }
        return null;
    }

    internal static void PatchSteps(Harmony harmony, Assembly[] assemblies)
    {
        var prefix = new HarmonyMethod(typeof(SpawnInstrumentation).GetMethod(nameof(StepPrefix), All));
        var finalizer = new HarmonyMethod(typeof(SpawnInstrumentation).GetMethod(nameof(StepFinalizer), All));
        foreach (string[] spec in StepSpecs)
        {
            var step = new Step { Name = spec[0] };
            Steps.Add(step);
            Type type = spec[1].Contains(",") ? Type.GetType(spec[1], false) : FindType(assemblies, spec[1]);
            if (type == null) { step.Detail = "type " + spec[1]; continue; }
            string signature = spec.Length > 3 ? spec[3] : string.Empty;
            MethodInfo[] methods = type.GetMethods(All | BindingFlags.DeclaredOnly)
                .Where(m => m.Name == spec[2] && !m.ContainsGenericParameters &&
                            (signature.Length == 0 || string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)) == signature))
                .ToArray();
            if (methods.Length == 0) { step.Detail = "method " + type.FullName + "." + spec[2] + (signature.Length > 0 ? "(" + signature + ")" : string.Empty); continue; }
            if (spec.Length > 4)
            {
                step.Gate = Steps.FirstOrDefault(s => s.Name == spec[4] && s.Resolved);
                if (step.Gate == null) { step.Detail = "gate " + spec[4] + " unresolved"; continue; }
            }
            var patched = new List<string>();
            foreach (MethodInfo method in methods)
            {
                MethodBase target = (MethodBase)IteratorMoveNext(method) ?? method;
                if (StepByMethod.ContainsKey(target)) continue;
                try
                {
                    harmony.Patch(target, prefix: prefix, finalizer: finalizer);
                    StepByMethod[target] = step;
                    patched.Add(target == method ? "call" : "MoveNext");
                }
                catch (Exception ex) { PatchFailures.Add(spec[0] + ": " + ex.GetType().Name + " " + ex.Message); }
            }
            step.Resolved = patched.Count > 0;
            step.Detail = patched.Count == 0 ? "patch failed" : string.Join("+", patched.Distinct());
        }
    }
}
