using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

// #1788 R6: the real shipped hull and production ApplyDoors, once per real Unity frame.
// Fixture boundaries match ShipCrossingChecks: an unspawned, disabled controller, replicated
// inputs written directly, and the door obstacle normally created by spawn-setup stage 4.
// No production method is patched. Every reflected production member predates e72e5d57;
// in particular, neither row reads or resets the new last-written caches.
public static class BlacksiteDoorApplyChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string TimingRow = "#1788 R6 door timing";
    private const string LateJoinRow = "#1788 R6 door late-join";
    private static readonly int OpenHash = Animator.StringToHash("Open");
    private static readonly int ClosedHash = Animator.StringToHash("Closed");
    private static readonly int OrbitHash = Animator.StringToHash("OpenInOrbit");

    private static bool SkipDestroy() => false;
    internal static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    internal static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    internal static void Replicate<T>(object target, string name, T value)
        => ((NetworkVariable<T>)Get(target, name)).Value = value;

    internal static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static void Check(List<string> failures, string row, string assertion, bool pass, string detail = null)
    {
        string label = row + ": " + assertion;
        Debug.Log((pass ? "PASS " : "FAIL ") + label + (detail == null ? "" : " [" + detail + "]"));
        if (!pass) failures.Add(label);
    }

    private static void Finish(List<string> failures)
    {
        if (failures.Count != 0) throw new Exception(string.Join(" | ", failures));
    }

    internal sealed class Hull : IDisposable
    {
        internal readonly Component Ship;
        internal readonly Animator Door;
        internal readonly Animator[] Lockers;
        internal readonly NavMeshObstacle DoorObstacle;
        internal readonly List<NavMeshObstacle> HullObstacles;
        internal readonly MethodInfo Apply;
        private GameObject root;
        private AssetBundle bundle;
        private bool ownsBundle;
        private readonly Harmony teardown = new Harmony("blacksite.native.1788.door-teardown");
        private readonly float captureDeltaTime = Time.captureDeltaTime;
        private readonly float timeScale = Time.timeScale;

        internal Hull(Assembly assembly)
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-blacksiteBundlePath");
                if (index < 0 || index + 1 >= args.Length)
                    throw new ArgumentException("#1788 R6 doors require -blacksiteBundlePath");
                bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteShip"));
                ownsBundle = bundle == null;
                if (ownsBundle) bundle = AssetBundle.LoadFromFile(args[index + 1]);
                var prefab = bundle != null ? bundle.LoadAsset<GameObject>("BlacksiteShip") : null;
                if (prefab == null) throw new Exception("#1788 R6 doors could not load the shipped BlacksiteShip");

                // Only teardown of unspawned NGO components is suppressed, not the method under test.
                teardown.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"),
                    prefix: new HarmonyMethod(typeof(BlacksiteDoorApplyChecks), nameof(SkipDestroy)));
                root = Object.Instantiate(prefab);
                root.name = "BlacksiteRetrieval_Ship";
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
                foreach (var audio in root.GetComponentsInChildren<AudioSource>(true)) { audio.Stop(); audio.enabled = false; }
                root.AddComponent(assembly.GetType(Ns + "BlacksiteShipNavigationRoot", true));
                Type shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
                Ship = root.AddComponent(shipType);
                ((Behaviour)Ship).enabled = false;
                Apply = AccessTools.Method(shipType, "ApplyDoors");
                if (Apply == null) throw new MissingMethodException(shipType.FullName, "ApplyDoors");
                AccessTools.Method(assembly.GetType(Ns + "BlacksiteBoardingGeometry", true), "Apply")
                    .Invoke(null, new object[] { root.transform });
                Transform door = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "AnimatedShipDoor");
                foreach (var collider in door.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                Door = door.GetComponent<Animator>();
                Transform closet = root.GetComponentsInChildren<Transform>(true).First(t => t.name == "StorageCloset");
                Lockers = closet.GetComponentsInChildren<Animator>(true);
                Set(Ship, "_door", Door);
                Set(Ship, "_lockers", Lockers);
                Set(Ship, "_landingRotation", Quaternion.identity);
                Replicate(Ship, "_hoverDeployment", false);
                Door.enabled = true;
                Door.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var locker in Lockers) { locker.enabled = true; locker.cullingMode = AnimatorCullingMode.AlwaysAnimate; }

                var specs = (IEnumerable)AccessTools.Method(assembly.GetType(Ns + "BlacksiteHullBlockers", true), "Specs")
                    .Invoke(null, new object[] { root.transform, closet, null });
                MethodInfo add = AccessTools.Method(shipType, "AddHullBlocker");
                foreach (object spec in specs)
                    add.Invoke(Ship, new[] { Get(spec, "Label"), Get(spec, "Center"), Get(spec, "Size") });
                HullObstacles = (List<NavMeshObstacle>)Get(Ship, "_hullObstacles");
                var blocker = new GameObject("BlacksiteDoorNavigation");
                blocker.transform.SetParent(root.transform, false);
                blocker.transform.localPosition = new Vector3(0f, 2f, 8.9f);
                DoorObstacle = blocker.AddComponent<NavMeshObstacle>();
                DoorObstacle.shape = NavMeshObstacleShape.Box;
                DoorObstacle.size = new Vector3(4.5f, 4.1f, .45f);
                DoorObstacle.carving = true;
                Set(Ship, "_doorObstacle", DoorObstacle);
                Physics.SyncTransforms();
                Time.timeScale = 1f;
                Time.captureDeltaTime = 1f / 60f;
            }
            catch { Dispose(); throw; }
        }

        internal async Task Ready()
        {
            // Let the real controllers initialise before poisoning parameters or taking a sample.
            // ApplyDoors has still NEVER run: this is the late joiner's first presentation call.
            await NextFrame();
            await NextFrame();
            if (HullObstacles.Count == 0 || !Door.isInitialized || Lockers.Length < 2 ||
                Lockers.Any(a => !a.isInitialized || !a.parameters.Any(p => p.type == AnimatorControllerParameterType.Bool && p.nameHash == OpenHash)) ||
                !Door.parameters.Any(p => p.type == AnimatorControllerParameterType.Bool && p.nameHash == ClosedHash) ||
                !Door.parameters.Any(p => p.type == AnimatorControllerParameterType.Bool && p.nameHash == OrbitHash))
                throw new Exception("FAIL #1788 R6 door fixture: shipped hull obstacles and initialised door/locker bools are required");
        }

        internal void ApplyDoors() => Apply.Invoke(Ship, null);
        internal bool HullsEnabled(bool enabled) => HullObstacles.All(o => o != null && o.enabled == enabled);

        public void Dispose()
        {
            try { if (root != null) Object.DestroyImmediate(root); }
            finally
            {
                teardown.UnpatchSelf();
                Time.captureDeltaTime = captureDeltaTime;
                Time.timeScale = timeScale;
                if (ownsBundle && bundle != null) bundle.Unload(false);
            }
        }
    }

    private struct Samples
    {
        internal int Frames;
        private long ticks, maxTicks, allocated;

        internal void Take(Hull hull)
        {
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            long beforeTicks = Stopwatch.GetTimestamp();
            hull.ApplyDoors();
            long elapsed = Stopwatch.GetTimestamp() - beforeTicks;
            allocated += GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
            ticks += elapsed;
            if (elapsed > maxTicks) maxTicks = elapsed;
            Frames++;
        }

        internal void Print(string phase)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[DoorTiming] phase={0} frames={1} meanMs={2:0.000} maxMs={3:0.000} allocBytesPerCall={4}",
                phase, Frames, ticks * 1000d / Stopwatch.Frequency / Frames,
                maxTicks * 1000d / Stopwatch.Frequency, allocated / Frames));
        }
    }

    public static async Task RunTiming(Assembly assembly)
    {
        var failures = new List<string>();
        using (var hull = new Hull(assembly))
        {
            await hull.Ready();
            Replicate(hull.Ship, "_phase", (byte)1); // Landed
            Replicate(hull.Ship, "_doorOpen", false);
            var parked = new Samples();
            bool parkedBlocked = true;
            for (int i = 0; i < 60; i++)
            {
                await NextFrame(); parked.Take(hull);
                parkedBlocked &= hull.HullsEnabled(true) && hull.DoorObstacle.enabled;
            }
            parked.Print("parked");
            Check(failures, TimingRow, "parked 60 frames keep closed-ground obstacles enabled", parked.Frames == 60 && parkedBlocked);

            Replicate(hull.Ship, "_doorOpen", true);
            var opening = new Samples();
            int afterGrace = 0;
            float openedAt = 0f, wallStart = Time.realtimeSinceStartup;
            bool openingGrounded = true, graceBlocked = false, openingClear = true;
            do
            {
                await NextFrame();
                if (opening.Frames == 0) openedAt = Time.time;
                opening.Take(hull);
                openingGrounded &= hull.HullsEnabled(true);
                if (opening.Frames == 1) graceBlocked = hull.DoorObstacle.enabled;
                if (Time.time - openedAt >= 1f) { afterGrace++; openingClear &= !hull.DoorObstacle.enabled; }
                if (Time.realtimeSinceStartup - wallStart > 30f) throw new Exception("FAIL " + TimingRow + ": opening grace did not finish in 30 seconds");
            } while (afterGrace < 30);
            opening.Print("opening");
            Check(failures, TimingRow, "opening spans one-second grace and 30 clear frames", afterGrace == 30 && graceBlocked && openingClear && openingGrounded);

            Replicate(hull.Ship, "_doorOpen", false);
            var closing = new Samples();
            bool closingBlocked = true;
            for (int i = 0; i < 60; i++)
            {
                await NextFrame(); closing.Take(hull);
                closingBlocked &= hull.HullsEnabled(true) && hull.DoorObstacle.enabled;
            }
            closing.Print("closing");
            Check(failures, TimingRow, "closing 60 frames restore closed-ground obstacles", closing.Frames == 60 && closingBlocked);

            Replicate(hull.Ship, "_phase", (byte)3); // Departing
            var liftOff = new Samples();
            bool liftedClear = true;
            for (int i = 0; i < 60; i++)
            {
                await NextFrame(); liftOff.Take(hull);
                liftedClear &= hull.HullsEnabled(false) && !hull.DoorObstacle.enabled;
            }
            liftOff.Print("lift-off");
            Check(failures, TimingRow, "lift-off 60 frames disable hull and door obstacles", liftOff.Frames == 60 && liftedClear);
        }
        Finish(failures);
    }

    public static async Task RunLateJoin(Assembly assembly)
    {
        var failures = new List<string>();
        using (var hull = new Hull(assembly))
        {
            await hull.Ready();
            // Replicated snapshot arrives before the first ApplyDoors, not as a transition seen by it.
            Replicate(hull.Ship, "_phase", (byte)1);
            Replicate(hull.Ship, "_doorOpen", true);
            Replicate(hull.Ship, "_lockerDoors", (byte)0b01);
            foreach (var obstacle in hull.HullObstacles) obstacle.enabled = false;
            hull.DoorObstacle.enabled = false;
            hull.Door.SetBool(ClosedHash, true);
            hull.Door.SetBool(OrbitHash, true);
            for (int i = 0; i < hull.Lockers.Length; i++) hull.Lockers[i].SetBool(OpenHash, (1 & (1 << i)) == 0);
            hull.ApplyDoors();
            Check(failures, LateJoinRow, "first snapshot writes every grounded hull obstacle", hull.HullsEnabled(true));
            Check(failures, LateJoinRow, "first open snapshot keeps door obstacle during grace", hull.DoorObstacle.enabled);
            Check(failures, LateJoinRow, "first snapshot writes both door animator bools", !hull.Door.GetBool(ClosedHash) && !hull.Door.GetBool(OrbitHash));
            for (int i = 0; i < hull.Lockers.Length; i++)
                Check(failures, LateJoinRow, "first snapshot writes locker " + i + " Open", hull.Lockers[i].GetBool(OpenHash) == ((1 & (1 << i)) != 0));

            // A read/compare-against-component implementation would heal these and fail this row.
            hull.HullObstacles[0].enabled = false;
            hull.Lockers[0].SetBool(OpenHash, false);
            await NextFrame();
            hull.ApplyDoors();
            Check(failures, LateJoinRow, "unchanged snapshot does not heal external hull write", !hull.HullObstacles[0].enabled);
            Check(failures, LateJoinRow, "unchanged snapshot does not heal external locker write", !hull.Lockers[0].GetBool(OpenHash));

            Replicate(hull.Ship, "_doorOpen", false);
            hull.ApplyDoors();
            Check(failures, LateJoinRow, "closing snapshot updates Closed and door obstacle", hull.Door.GetBool(ClosedHash) && !hull.Door.GetBool(OrbitHash) && hull.DoorObstacle.enabled);
            Replicate(hull.Ship, "_doorOpen", true);
            hull.ApplyDoors();
            Check(failures, LateJoinRow, "reopening snapshot starts blocked grace", !hull.Door.GetBool(ClosedHash) && hull.DoorObstacle.enabled);
            float openedAt = Time.time, wallStart = Time.realtimeSinceStartup;
            do
            {
                await NextFrame(); hull.ApplyDoors();
                if (Time.realtimeSinceStartup - wallStart > 30f) throw new Exception("FAIL " + LateJoinRow + ": reopening grace did not finish in 30 seconds");
            } while (Time.time - openedAt <= 1.05f || Time.realtimeSinceStartup - wallStart <= 1.05f);
            Check(failures, LateJoinRow, "reopening clears door obstacle after real-frame grace", !hull.DoorObstacle.enabled && !hull.Door.GetBool(ClosedHash));
        }
        Finish(failures);
    }
}
