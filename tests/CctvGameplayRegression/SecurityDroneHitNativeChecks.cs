using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Unity.Netcode;
using UnityEngine;

// Copied into the isolated Unity project by the native fixture runner, not compiled
// against CctvGameplayRegression's Unity stubs. All decisions run in the candidate DLLs.
// #1878: the Security Drone prefab the candidate's SecurityDroneAssets prepares, hit by
// vanilla's shovel and shotgun casts replayed with their own masks, radii and lookups.
public static class SecurityDroneHitNativeChecks
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic |
                                         BindingFlags.Instance | BindingFlags.Static;
    private const string DroneNamespace = "Y4NGZCompany.Facility.Security.Drone.";
    // Shovel.HitShovel: SphereCastAll(camera + camera.right * -0.35, 0.8, camera.forward, 1.5, shovelMask, Collide).
    private const int ShovelMask = 1084754248;
    private const float ShovelSideOffset = -0.35f;
    private const float ShovelRadius = 0.8f;
    private const float ShovelReach = 1.5f;
    // ShotgunItem.ShootGun: SphereCastNonAlloc(new Ray(position - forward * 10, forward), 5, hits[10], 15, 524288, Collide).
    private const int ShotgunMask = 524288;
    private const float ShotgunBackOffset = 10f;
    private const float ShotgunRadius = 5f;
    private const float ShotgunReach = 15f;
    private const int ShotgunBufferSize = 10;
    private const int EnemiesLayer = 19;
    // Shovel.HitShovel sends hits whose transform is on Room (8) or Colliders (11) to its surface branch.
    private const int RoomLayer = 8;
    private const int CollidersLayer = 11;
    // Fixture input: a standing player's eye height above the floor the drone hovers over.
    private const float EyeHeight = 1.65f;
    private const float CloseShovelDistance = 0.6f;
    private static readonly float[] ShotgunDistances = { 3f, 8f };
    private static readonly Vector3 FixturePosition = new Vector3(-4096f, 4096f, 4096f);

    public static IEnumerator Run(Assembly cctv, IList<string> log, Action<string> record, Action<string> fail)
    {
        Context context = null;
        yield return Row("prerequisites", () => Prerequisites(cctv, log, record, value => context = value), record, fail);
        if (context == null)
            yield break;

        yield return Row("drone_hitbox_owns_kinematic_body", () => HitboxBody(context), record, fail);
        yield return Row("drone_shovel_cast_finds_hittable", () => ShovelCast(context, record), record, fail);
        yield return Row("drone_shotgun_cast_finds_collision_detect", () => ShotgunCast(context, record), record, fail);
    }

    private static IEnumerator Prerequisites(Assembly cctv, IList<string> log, Action<string> record, Action<Context> ready)
    {
        Require(cctv != null, "the candidate LethalCCTV assembly is required");
        Require(Application.isPlaying, "native rows require Unity PlayMode");
        Require(StartOfRound.Instance != null && RoundManager.Instance != null,
            "the existing native host fixture must be initialized (EnemyAI.Awake reads RoundManager.Instance)");
        Require(NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening,
            "these isolated rows must not mutate a live network session");
        Require(LayerMask.NameToLayer("Enemies") == EnemiesLayer,
            "the fixture must import the game's Enemies layer as layer 19 (the vanilla shotgun mask)");
        Require((StartOfRound.Instance.collidersAndRoomMaskAndDefault & 1) != 0,
            "vanilla world occlusion mask must include Default");
        Physics.SyncTransforms();
        Require(!Physics.CheckBox(FixturePosition, Vector3.one * 40f, Quaternion.identity, ~0,
            QueryTriggerInteraction.Collide), "drone-hit fixture region overlaps existing geometry");
        ready(new Context(cctv, log, record));
        yield break;
    }

    private static IEnumerator HitboxBody(Context context)
    {
        using (var world = new World(context))
        {
            Collider hitbox = world.Hitbox;
            string hitboxPath = world.PathOf(hitbox.transform);
            Require(hitbox.isTrigger, "'" + hitboxPath + "' must be a trigger");
            Require(hitbox.gameObject.layer == EnemiesLayer,
                "'" + hitboxPath + "' is on layer " + hitbox.gameObject.layer + ", not Enemies (19)");
            Rigidbody body = hitbox.attachedRigidbody;
            Require(body != null, "'" + hitboxPath + "' has no attachedRigidbody");
            Require(body.gameObject == hitbox.gameObject,
                hitbox.name + " attachedRigidbody is owned by '" + world.PathOf(body.transform) + "'" +
                (body.gameObject == world.Drone ? " (the drone root)" : string.Empty) +
                ", not by '" + hitboxPath + "'");
            Require(body.isKinematic, "'" + hitboxPath + "' own Rigidbody is not kinematic");
            Require(!body.useGravity, "'" + hitboxPath + "' own Rigidbody uses gravity");
        }
        yield break;
    }

    private static IEnumerator ShovelCast(Context context, Action<string> record)
    {
        using (var world = new World(context))
        {
            int occlusion = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
            // The far probe is where a chasing drone holds (#1878 C8); the close one is a drone right in the player's face.
            foreach (float distance in new[] { context.StandoffDistance, CloseShovelDistance })
            {
                Transform eye = world.PlaceEye(distance);
                RaycastHit[] hits = Physics.SphereCastAll(eye.position + eye.right * ShovelSideOffset, ShovelRadius,
                    eye.forward, ShovelReach, ShovelMask, QueryTriggerInteraction.Collide);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                var seen = new List<string>();
                IHittable target = null;
                EnemyAICollisionDetect detect = null;
                RaycastHit chosen = default;
                foreach (RaycastHit hit in hits)
                {
                    if (!world.Owns(hit.collider))
                        continue;
                    int layer = hit.transform.gameObject.layer;
                    bool hittable = hit.transform.TryGetComponent(out IHittable candidate);
                    EnemyAICollisionDetect candidateDetect = hit.transform.GetComponent<EnemyAICollisionDetect>();
                    // An initial overlap reports point zero, which vanilla never occlusion-tests.
                    bool occluded = hit.point != Vector3.zero && Physics.Linecast(eye.position, hit.point,
                        out RaycastHit _, occlusion, QueryTriggerInteraction.Ignore);
                    seen.Add(Describe(world, hit, hittable, candidateDetect, occluded));
                    if (target == null && layer != RoomLayer && layer != CollidersLayer && hittable && !occluded &&
                        candidateDetect != null && candidateDetect.mainScript == world.Ai)
                    {
                        target = candidate;
                        detect = candidateDetect;
                        chosen = hit;
                    }
                }

                string at = "vanilla shovel cast at " + F(distance) + " m";
                Require(seen.Count > 0, at + " hit no drone collider (" + hits.Length + " hits)");
                Require(target != null, at + " found no drone IHittable on RaycastHit.transform: " + string.Join("; ", seen));
                Require(ReferenceEquals(target, detect),
                    at + " resolved an IHittable other than the drone's EnemyAICollisionDetect on '" +
                    world.PathOf(chosen.transform) + "'");
                // No live session: EnemyAICollisionDetect.Hit runs EnemyAI.HitEnemyOnLocalClient, whose
                // HitEnemyServerRpc returns at its NetworkManager listening gate, so no damage is applied.
                int hpBefore = world.Ai.enemyHP;
                Require(target.Hit(1, eye.forward, null, true, 1), at + ": the drone's IHittable.Hit returned false");
                record("DRONE_HIT_DETAIL shovel distanceM=" + F(distance) +
                       " eyeToHitboxM=" + F(Vector3.Distance(eye.position, world.Hitbox.bounds.center)) +
                       " hit=" + world.PathOf(chosen.collider.transform) + "->" + world.PathOf(chosen.transform) +
                       " castDistanceM=" + F(chosen.distance) + " initialOverlap=" + (chosen.point == Vector3.zero ? "yes" : "no") +
                       " hitDispatched=true hp=" + hpBefore + "->" + world.Ai.enemyHP +
                       " serverRpc=not-listening damage=UNVERIFIED");
            }
        }
        yield break;
    }

    private static IEnumerator ShotgunCast(Context context, Action<string> record)
    {
        using (var world = new World(context))
        {
            int occlusion = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
            var buffer = new RaycastHit[ShotgunBufferSize];
            foreach (float distance in ShotgunDistances)
            {
                Transform eye = world.PlaceEye(distance);
                Vector3 position = eye.position;
                Vector3 forward = eye.forward;
                int count = Physics.SphereCastNonAlloc(new Ray(position - forward * ShotgunBackOffset, forward),
                    ShotgunRadius, buffer, ShotgunReach, ShotgunMask, QueryTriggerInteraction.Collide);
                var seen = new List<string>();
                bool found = false;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = buffer[i];
                    if (!world.Owns(hit.collider))
                        continue;
                    EnemyAICollisionDetect detect = hit.transform.GetComponent<EnemyAICollisionDetect>();
                    bool hittable = hit.transform.TryGetComponent(out IHittable _);
                    bool occluded = Physics.Linecast(position, hit.point, out RaycastHit _, occlusion,
                        QueryTriggerInteraction.Ignore);
                    seen.Add(Describe(world, hit, hittable, detect, occluded));
                    if (found || detect == null || detect.mainScript != world.Ai || hit.distance <= 0f || occluded || !hittable)
                        continue;
                    found = true;
                    float range = Vector3.Distance(position, hit.point);
                    int force = range < 3.7f ? 5 : range < 6f ? 3 : 2;
                    record("DRONE_HIT_DETAIL shotgun distanceM=" + F(distance) +
                           " hit=" + world.PathOf(hit.collider.transform) + "->" + world.PathOf(hit.transform) +
                           " castDistanceM=" + F(hit.distance) + " rangeM=" + F(range) + " vanillaForce=" + force);
                }

                string at = "vanilla shotgun cast at " + F(distance) + " m";
                Require(seen.Count > 0, at + " hit no drone collider (" + count + " hits)");
                Require(found, at + " found no drone EnemyAICollisionDetect on RaycastHit.transform: " + string.Join("; ", seen));
            }
        }
        yield break;
    }

    private static string Describe(World world, RaycastHit hit, bool hittable, EnemyAICollisionDetect detect, bool occluded)
    {
        string main = detect == null ? "-" : detect.mainScript == world.Ai ? "drone" : detect.mainScript == null ? "null" : "other";
        return "collider=" + world.PathOf(hit.collider.transform) + " transform=" + world.PathOf(hit.transform) +
               " layer=" + hit.transform.gameObject.layer + " distance=" + F(hit.distance) +
               " IHittable=" + (hittable ? "yes" : "no") +
               " EnemyAICollisionDetect=" + (detect == null ? "none" : "yes") + " mainScript=" + main +
               " occluded=" + (occluded ? "yes" : "no");
    }

    private sealed class Context
    {
        internal readonly Type Ai;
        internal readonly GameObject Prefab;
        internal readonly string HitboxName;
        internal readonly float HoverHeight;
        internal readonly float StandoffDistance;

        internal Context(Assembly cctv, IList<string> log, Action<string> record)
        {
            Type assets = cctv.GetType(DroneNamespace + "SecurityDroneAssets", true);
            Type math = cctv.GetType(DroneNamespace + "SecurityDroneMath", true);
            Ai = cctv.GetType(DroneNamespace + "SecurityDroneAI", true);
            HitboxName = (string)Read(cctv.GetType(DroneNamespace + "SecurityDroneNodes", true), null, "DroneCollider");
            HoverHeight = (float)Read(math, null, "HoverHeightMeters");
            StandoffDistance = (float)Read(math, null, "ChaseStandoffMeters");
            float drop = HoverHeight - EyeHeight;
            Require(drop > 0f && StandoffDistance > drop && CloseShovelDistance > drop,
                "hover height " + F(HoverHeight) + " m leaves no standing eye position at the probe distances");

            // Plugin load's registration (SurveillanceBootstrap.Initialize), which the fixture's boot does not make.
            int logStart = log?.Count ?? 0;
            Call(assets, "EnsureRegistered");
            List<string> registration = DroneLog(log, logStart);
            foreach (string line in registration)
                record("DRONE_HIT_NOTE registration " + line);
            Prefab = (GameObject)Read(assets, null, "DronePrefab");
            Require(Prefab != null, "SecurityDroneAssets.EnsureRegistered left DronePrefab null; registration log: " +
                                    (registration.Count == 0 ? "none" : string.Join(" | ", registration)));
            Require(Prefab.GetComponent(Ai) != null, "the prepared drone prefab carries no SecurityDroneAI");
            Require(Prefab.transform.Find(HitboxName) != null, "the prepared drone prefab has no '" + HitboxName + "' node");
            record("DRONE_HIT_DETAIL prefab=SecurityDroneAssets.DronePrefab(EnsureRegistered) name=" + Prefab.name +
                   " hitbox=" + HitboxName + " hoverM=" + F(HoverHeight) + " standoffM=" + F(StandoffDistance) +
                   " eyeM=" + F(EyeHeight));
        }
    }

    private sealed class World : IDisposable
    {
        private readonly Context _context;
        internal readonly GameObject Root;
        internal readonly GameObject Drone;
        internal readonly EnemyAI Ai;
        internal readonly Collider Hitbox;
        private Transform _eye;

        internal World(Context context)
        {
            _context = context;
            Root = new GameObject("SecurityDroneHitNativeWorld");
            try
            {
                // Inactive while the clone is placed, so nothing wakes before the AI is disabled.
                Root.SetActive(false);
                Root.transform.SetPositionAndRotation(FixturePosition, Quaternion.identity);
                Drone = UnityEngine.Object.Instantiate(context.Prefab, Root.transform, false);
                Drone.name = context.Prefab.name;
                Drone.transform.localPosition = Vector3.zero;
                Drone.transform.localRotation = Quaternion.identity;
                Ai = Drone.GetComponent(context.Ai) as EnemyAI;
                Require(Ai != null, "the drone clone's SecurityDroneAI is not an EnemyAI");
                // Never network-spawned: activation runs Awake only; Start, Update and LateUpdate stay off.
                Ai.enabled = false;
                Root.SetActive(true);
                Transform node = Drone.transform.Find(context.HitboxName);
                Hitbox = node != null ? node.GetComponent<Collider>() : null;
                Require(Hitbox != null && Hitbox.enabled && Hitbox.gameObject.activeInHierarchy,
                    "the drone clone's '" + context.HitboxName + "' has no active collider");
                Physics.SyncTransforms();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // A standing player's eye: on the floor the drone hovers HoverHeight above, in front of the drone,
        // `distance` from the drone root (SecurityDroneAI's contact metric), looking at the hitbox centre.
        internal Transform PlaceEye(float distance)
        {
            float drop = _context.HoverHeight - EyeHeight;
            Vector3 front = Vector3.ProjectOnPlane(Drone.transform.forward, Vector3.up).normalized;
            Vector3 root = Drone.transform.position;
            Vector3 position = root + front * Mathf.Sqrt(distance * distance - drop * drop) + Vector3.down * drop;
            if (_eye == null)
            {
                _eye = new GameObject("SecurityDroneHitNativeEye").transform;
                _eye.SetParent(Root.transform, false);
            }
            _eye.SetPositionAndRotation(position, Quaternion.LookRotation(Hitbox.bounds.center - position, Vector3.up));
            Physics.SyncTransforms();
            Near(Vector3.Distance(_eye.position, root), distance, "eye distance to the drone root");
            return _eye;
        }

        internal bool Owns(Collider collider)
        {
            return collider != null && collider.transform.IsChildOf(Drone.transform);
        }

        internal string PathOf(Transform node)
        {
            string path = node.name;
            for (Transform parent = node.parent; parent != null && parent != Root.transform; parent = parent.parent)
                path = parent.name + "/" + path;
            return path;
        }

        public void Dispose()
        {
            if (Root != null)
                UnityEngine.Object.DestroyImmediate(Root);
            Physics.SyncTransforms();
        }
    }

    private static List<string> DroneLog(IList<string> log, int start)
    {
        var lines = new List<string>();
        if (log == null)
            return lines;
        for (int index = start; index < log.Count; index++)
        {
            string line = log[index];
            if (line == null || line.IndexOf("[SecurityDrone]", StringComparison.Ordinal) < 0)
                continue;
            int end = line.IndexOfAny(new[] { '\r', '\n' });
            lines.Add(end < 0 ? line : line.Substring(0, end));
        }
        return lines;
    }

    private static IEnumerator Row(string name, Func<IEnumerator> body, Action<string> record, Action<string> fail)
    {
        IEnumerator iterator = null;
        Exception error = null;
        try { iterator = body(); }
        catch (Exception ex) { error = ex; }
        while (error == null && iterator != null)
        {
            bool next = false;
            try { next = iterator.MoveNext(); }
            catch (Exception ex) { error = ex; }
            if (!next || error != null)
                break;
            yield return iterator.Current;
        }
        try { (iterator as IDisposable)?.Dispose(); }
        catch (Exception ex) { error = error ?? ex; }
        if (error == null)
        {
            record("DRONE_HIT " + name + " PASS");
        }
        else
        {
            while (error is TargetInvocationException && error.InnerException != null)
                error = error.InnerException;
            string message = "DRONE_HIT " + name + " FAIL " + error.GetType().Name + ": " + error.Message;
            record(message);
            fail(message);
        }
    }

    private static object Call(Type type, string name, params object[] arguments)
    {
        MethodInfo method = type.GetMethod(name, Members);
        if (method == null) throw new MissingMethodException(type.FullName, name);
        return method.Invoke(null, arguments);
    }

    private static object Read(Type type, object target, string name)
    {
        FieldInfo field = type.GetField(name, Members);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = type.GetProperty(name, Members);
        if (property == null) throw new MissingMemberException(type.FullName, name);
        return property.GetValue(target);
    }

    private static string F(float value)
    {
        return value.ToString("F2", CultureInfo.InvariantCulture);
    }

    private static void Near(float actual, float expected, string label)
    {
        Require(Mathf.Abs(actual - expected) < 0.005f, label + ": expected " + expected + ", got " + actual);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
