using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Playables;

// #874 S3.1: a READ-ONLY probe of the rifle support-hand pose on the real assets. It builds the
// production actor from the actual BlacksiteSoldierVanilla prefab, binds the authored rig, attaches
// the real MX16A4 world model from -f2WeaponBundlePath under BlacksiteWeaponRoot, and drives the
// production path only: UpdateEquipmentPresentation -> DriveAimPose -> Animator.Update -> the aim
// helper's EvaluatePose. BlacksiteRiflePose.Apply is never called directly, so SetCarrying, the
// release predicate and hand ownership are the production ones. Every pose is captured twice: RAW
// after Animator.Update and before the solver, SOLVED after EvaluatePose. Measurements are logged
// and checked against the #874 S3.2 grip, anatomy and hand-ownership contracts below.
//
// Anatomical angle derivation, documented because the numbers are only meaningful with it. Once,
// on a freshly rebound actor (Animator.Rebind puts the skeleton back on the authored bind pose),
// three axes are read off this rig rather than assumed:
//   T = forearm-local direction forearm->hand          (long axis: pronation/supination twist)
//   F = forearm-local palm normal, projected off T     (radial/ulnar deviation axis)
//   D = cross(T, F)                                    (flexion/extension axis, medio-lateral)
// where the palm normal is cross(hand->indexProximal, hand->littleProximal) for the left hand and
// its negation for the right, so both point out of their palm. The bind hand-in-forearm rotation is
// kept as BindRel. At any sample the wrist is Inverse(forearm.rotation)*hand.rotation, taken
// relative to BindRel, then split swing/twist about T: the twist angle about T is the
// pronation/supination, and the residual swing's angle-axis vector is projected onto D (flexion,
// positive by the right-hand rule about D) and onto F (deviation). All three are degrees away from
// the bind pose, not absolute joint angles. The elbow bend is the angle between upper->forearm and
// forearm->hand (0 = straight) and its bend plane is the elbow's perpendicular offset from the
// shoulder-wrist chord, expressed in the soldier root's own axes.
//
// Boundaries: -batchmode -nographics, so nothing is rendered and no view is inspected; the
// -executeMethod run elapses no frames, so every frame is stepped by hand and Time.time never
// advances (the carry-release window is therefore moved by writing _carryReleaseUntil, and each
// such line says so); the Y4NGZUpgrades bridge is absent, so the real model is attached by the fixture;
// authority is flipped with a Harmony prefix on IsServerAuthority and mission cargo carriage with
// one on HasOccupiedCargoHands, exactly as the lifecycle fixture flips authority.
public static class BlacksiteRiflePoseProbeChecks
{
    private const string Tag = "[PROBE][RiflePose] ";
    private const float Dt = 1f / 30f;
    private const byte BoardedPoseFlag = 1 << 4;

    private static bool server = true, carrier = false;
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool Carrier(ref bool __result) { __result = carrier; return false; }

    private static Type _soldierType, _rigType, _stateType, _aimType, _rifleType, _tuningType;
    private static MethodInfo _driveAim, _equipment, _attach, _aimHelper, _rigApply, _combat, _trigger, _evaluate;
    private static PropertyInfo _handOwner;
    private static FieldInfo _supportWeightField, _rifleField;
    private static Vector3 _supportPalm, _dominantPalm;
    private static readonly List<GameObject> Objects = new List<GameObject>();
    private static readonly StringBuilder Json = new StringBuilder();
    private static readonly List<string> Missing = new List<string>();
    private static int captures, states, jsonEntries;
    private static string modelSource = "unknown";
    private static Animator _boneOwner;
    private static int[] _restoreOrder = new int[0];

    // #874 S3.2 bounds, all stated in the runtime policy and re-stated here so the fixture fails
    // loudly if the two ever drift apart. Anatomical limits for a rifle support hand: the wrist may
    // pronate/supinate 25 deg either side of the bind pose after the forearm has absorbed the rest,
    // flex/extend 50 deg and deviate 25 deg; the hand may spin 30 deg about the contact normal to
    // get there. The palm normal bound is the grip contract itself, the support gap is a tenth of
    // the 0.08 m FireReadiness gate, and the per-frame travel bound is derived below.
    private const float TwistLimit = 25f, FlexLimit = 70f, DeviationLimit = 30f, WrapLimit = 45f, SwivelLimit = 35f;
    private const float PalmNormalLimit = 20f;
    private const float SupportGapLimit = .01f;
    private const float DominantGapLimit = .001f;
    // 0.16 s at 30 fps is 4.8 frames, so a full-scale support blend advances at most 0.209 of the
    // solve's own displacement per frame. The largest clip-to-grip distance measured is 0.962 m,
    // giving 0.200 m; rounded to 0.30 m because a fast clip (the death fall) moves both ends of that
    // interpolation inside one frame. The pre-change 0.632 m one-frame teleport fails it twice over.
    private const float SupportStepLimit = .3f;
    private const float BendPlaneLimit = 45f;
    // A rendered support hand is open, not gripping, below this proximal curl (S3.1 section 3).
    private const float OpenHandCurl = 20f;
    private const float GripSlabHalfDepth = .02f;

    private static Vector3 GripNormal, GripFingers, GripThumb;
    private static string GripSource = "unmeasured";
    private static bool GripKnown;

    private sealed class HandMetrics
    {
        internal float RawVsBind, RawFlex, RawDev, RawTwist, SolFlex, SolDev, SolTwist;
        internal float HandMoved, PlaneTurn, PalmVsGrip, RawBend, SolBend, MinProximalCurl;
        internal Vector3 SolHandPos, RawHandPos, SolPalmInModel;
    }
    private static HandMetrics LeftMetrics = new HandMetrics(), RightMetrics = new HandMetrics();
    private static Vector3 _lastRawHand, _lastSolvedHand;
    private static bool _lastSupportSampled, _skipNextStep;

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    // #874 S3.2: the probe's measurements turned into assertions. They are collected rather than
    // thrown so one run reports every violation instead of only the first, and the run fails at the
    // end if the list is not empty. Every text carries its own measured number.
    private static readonly List<string> Failures = new List<string>();
    private static void Expect(bool ok, string text)
    {
        Debug.Log(Tag + (ok ? "OK " : "FAIL ") + text);
        if (!ok) Failures.Add(text);
    }
    private static object Get(object t, string n) => AccessTools.Field(t.GetType(), n).GetValue(t);
    private static void Set(object t, string n, object v) => AccessTools.Field(t.GetType(), n).SetValue(t, v);
    private static object Prop(object t, string n) => AccessTools.Property(t.GetType(), n).GetValue(t);
    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static string F4(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
    private static string V(Vector3 v) => "(" + F4(v.x) + "," + F4(v.y) + "," + F4(v.z) + ")";
    private static string Q(Quaternion q) => "(" + F4(q.x) + "," + F4(q.y) + "," + F4(q.z) + "," + F4(q.w) + ")";
    private static string JV(Vector3 v) => "[" + F4(v.x) + "," + F4(v.y) + "," + F4(v.z) + "]";
    private static string JQ(Quaternion q) => "[" + F4(q.x) + "," + F4(q.y) + "," + F4(q.z) + "," + F4(q.w) + "]";

    private static readonly HumanBodyBones[][] LeftFingers =
    {
        new[]{HumanBodyBones.LeftThumbProximal,HumanBodyBones.LeftThumbIntermediate,HumanBodyBones.LeftThumbDistal},
        new[]{HumanBodyBones.LeftIndexProximal,HumanBodyBones.LeftIndexIntermediate,HumanBodyBones.LeftIndexDistal},
        new[]{HumanBodyBones.LeftMiddleProximal,HumanBodyBones.LeftMiddleIntermediate,HumanBodyBones.LeftMiddleDistal},
        new[]{HumanBodyBones.LeftRingProximal,HumanBodyBones.LeftRingIntermediate,HumanBodyBones.LeftRingDistal},
        new[]{HumanBodyBones.LeftLittleProximal,HumanBodyBones.LeftLittleIntermediate,HumanBodyBones.LeftLittleDistal}
    };
    private static readonly HumanBodyBones[][] RightFingers =
    {
        new[]{HumanBodyBones.RightThumbProximal,HumanBodyBones.RightThumbIntermediate,HumanBodyBones.RightThumbDistal},
        new[]{HumanBodyBones.RightIndexProximal,HumanBodyBones.RightIndexIntermediate,HumanBodyBones.RightIndexDistal},
        new[]{HumanBodyBones.RightMiddleProximal,HumanBodyBones.RightMiddleIntermediate,HumanBodyBones.RightMiddleDistal},
        new[]{HumanBodyBones.RightRingProximal,HumanBodyBones.RightRingIntermediate,HumanBodyBones.RightRingDistal},
        new[]{HumanBodyBones.RightLittleProximal,HumanBodyBones.RightLittleIntermediate,HumanBodyBones.RightLittleDistal}
    };
    private static readonly string[] FingerNames = { "thumb", "index", "middle", "ring", "little" };

    private sealed class Side
    {
        internal string Name;
        internal Transform Upper, Fore, Hand, Middle, Index, Little, Thumb;
        internal Quaternion BindRel;
        internal Vector3 T, Fa, D, PalmLocal;
        internal HumanBodyBones[][] Fingers;
    }

    private sealed class Actor
    {
        internal GameObject Root;
        internal EnemyAI Soldier;
        internal object Rig, Aim;
        internal Animator Animator;
        internal Transform WeaponRoot, Muzzle, Model;
        internal Side Left, Right;
        internal string Peer, Loadout;
        internal bool Human;
    }

    private sealed class Snap
    {
        internal Vector3[] Pos = new Vector3[(int)HumanBodyBones.LastBone];
        internal Quaternion[] Rot = new Quaternion[(int)HumanBodyBones.LastBone];
        internal bool[] Mapped = new bool[(int)HumanBodyBones.LastBone];
        internal Vector3 RootPos, WeaponRootPos, ModelPos, MuzzlePos, MuzzleFwd, SupportWorld, DominantWorld, LeftPalm, RightPalm;
        internal Quaternion RootRot, WeaponRootRot, ModelRot;
        internal Vector3 ModelRight, ModelUp, ModelFwd;
    }

    // ---------------------------------------------------------------- entry
    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".riflepose");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        _soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        _rigType = assembly.GetType(ns + "BlacksiteSoldierRigBinding", true);
        _stateType = assembly.GetType(ns + "BlacksiteSoldierSpawnState", true);
        _aimType = assembly.GetType(ns + "BlacksiteSoldierAimPose", true);
        _rifleType = assembly.GetType(ns + "BlacksiteRiflePose", true);
        _tuningType = assembly.GetType(ns + "BlacksiteRetrievalTuning", true);
        var assetsType = assembly.GetType(ns + "BlacksiteEquipmentAssets", true);
        _driveAim = AccessTools.Method(_soldierType, "DriveAimPose");
        _equipment = AccessTools.Method(_soldierType, "UpdateEquipmentPresentation");
        _attach = AccessTools.Method(_soldierType, "TryAttachHostedWeapon");
        _aimHelper = AccessTools.Method(_soldierType, "EnsureAimPoseHelper");
        _rigApply = AccessTools.Method(_soldierType, "ApplyRigBinding");
        _combat = AccessTools.Method(_soldierType, "EnsureCombatController");
        _trigger = AccessTools.Method(_soldierType, "TriggerAnimationNetworked");
        _handOwner = AccessTools.Property(_soldierType, "CurrentHandOwner");
        _evaluate = AccessTools.Method(_aimType, "EvaluatePose");
        _rifleField = AccessTools.Field(_aimType, "_rifle");
        _supportWeightField = AccessTools.Field(_rifleType, "_supportWeight");
        _supportPalm = (Vector3)AccessTools.Field(_rifleType, "SupportPalm").GetValue(null);
        _dominantPalm = (Vector3)AccessTools.Field(_rifleType, "DominantPalm").GetValue(null);
        Check(_driveAim != null && _evaluate != null && _rifleField != null && _supportWeightField != null,
            "the production aim path, the rifle solver and its support weight are reachable");

        var args = Environment.GetCommandLineArgs();
        int contractsIndex = Array.IndexOf(args, "-contractsBundlePath");
        int equipmentIndex = Array.IndexOf(args, "-equipmentBundlePath");
        Check(contractsIndex >= 0 && equipmentIndex >= 0, "the pose probe needs -contractsBundlePath and -equipmentBundlePath");
        const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
        var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(prefabPath))
            ?? AssetBundle.LoadFromFile(args[contractsIndex + 1]);
        Check(contracts != null, "contracts bundle loadback");
        var prefab = contracts.LoadAsset<GameObject>(prefabPath);
        Check(prefab != null, "actual production soldier prefab");
        var equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteBaton_Visual"))
            ?? AssetBundle.LoadFromFile(args[equipmentIndex + 1]);
        Check(equipment != null, "equipment bundle loadback");
        AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
        AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);

        harmony.Patch(AccessTools.Method(_soldierType, "IsServerAuthority"),
            prefix: new HarmonyMethod(typeof(BlacksiteRiflePoseProbeChecks), nameof(Server)));
        harmony.Patch(AccessTools.PropertyGetter(_soldierType, "HasOccupiedCargoHands"),
            prefix: new HarmonyMethod(typeof(BlacksiteRiflePoseProbeChecks), nameof(Carrier)));
        harmony.Patch(AccessTools.Method(_rifleType, "Apply"),
            prefix: new HarmonyMethod(typeof(BlacksiteRiflePoseProbeChecks), nameof(SolverEntry)));
        Json.Append("[");
        try
        {
            PrefetchWeaponModel();
            _weaponFailure?.Throw();
            GameObject template = _weaponTemplate;
            foreach (bool authority in new[] { true, false })
                RunRifle(prefab, template, authority);
            RunBaton(assembly, prefab);
            RunStroll(assembly, prefab);
            WriteJson();
            if (Failures.Count > 0)
                throw new Exception("#874 S3.2: " + Failures.Count + " rifle pose assertion(s) failed (each is also a "
                    + Tag.Trim() + " FAIL line in this log):" + Environment.NewLine + "  "
                    + string.Join(Environment.NewLine + "  ", Failures.Take(30).ToArray()));
            Debug.Log("PASS rifle pose probe: " + states + " named layer-0 animator states resolved on the real controller and "
                + captures + " raw/solved capture pairs taken on 3 peers (rifle host, rifle client, baton host) from the actual "
                + "BlacksiteSoldierVanilla prefab with the " + modelSource + "; every capture logged wrist "
                + "flexion/deviation/twist, elbow bend and bend plane, palm normal against the model axes, every mapped "
                + "finger curl and the weapon frame, raw and solved, and " + jsonEntries
                + " poses were written to artifacts/s32-evidence/poses.json"
                + (Missing.Count == 0 ? "; every requested state exists" : "; absent optional states: " + string.Join(",", Missing.ToArray()))
                + "; and in every settled Weapon-owned state the Carry layer weight is 0, the raw support wrist carries the clip's own "
                + "articulation, the solved palm sits within " + F(PalmNormalLimit) + " deg of the grip frame measured from the weapon's own "
                + "handguard section with SupportError under " + F(SupportGapLimit) + " m and the dominant seating under " + F4(DominantGapLimit)
                + " m, the support wrist stays inside " + F(FlexLimit) + "/" + F(DeviationLimit) + "/" + F(TwistLimit)
                + " deg of flexion/deviation/twist from bind, the dominant elbow bend plane stays within " + F(BendPlaneLimit)
                + " deg of the raw clip at 25 up and 20 down, one cargo cycle leaves the raw dominant arm where it found it, no ownership "
                + "transition moves the solve's support displacement more than " + F(SupportStepLimit)
                + " m in a frame, at rest the rifle's grip axis lies within " + F(RestAxisLimit) + " deg of the solver's own palms in "
                + "RifleIdle, RestWalkForward and RestRunForward, a hop too short for the jump clip keeps the rifle drawn and gripped (or the "
                + "cargo carried) and takes no hands on the host's navigator, a Disabled weapon keeps its support grip, and the baton loadout builds no rifle "
                + "solver and holds no carry weight.");
        }
        finally
        {
            server = true; carrier = false; _boneOwner = null;
            harmony.UnpatchSelf();
            foreach (var go in Objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            Objects.Clear();
            if (_ownedWeaponBundle != null) _ownedWeaponBundle.Unload(false);
            _ownedWeaponBundle = null; _weaponTemplate = null; _weaponFailure = null; MeshData.Clear();
        }
    }

    // ---------------------------------------------------------------- the weapon model
    // #874 S3.2: the MX16A4 mesh is not readable (isReadable=false), and Unity hands out its vertex data
    // only until the first frame has played. So the template is loaded, and every mesh's vertices and
    // normals copied, before that frame: by Run itself on the focused Motion path, which calls it before
    // its first await, and by this prefetch at the head of the All path, whose probe runs many awaited
    // frames later. Plain Unity types only: All hands the probe the isolated assembly HandoffChecks
    // writes later. A load failure is kept and thrown by Run, where the probe's row stands. The bundle
    // it loaded (never one reused by filename) stays loaded under the template until Run's finally.
    private static GameObject _weaponTemplate;
    private static AssetBundle _ownedWeaponBundle;
    private static ExceptionDispatchInfo _weaponFailure;
    private static readonly Dictionary<Mesh, Vector3[][]> MeshData = new Dictionary<Mesh, Vector3[][]>();

    public static void PrefetchWeaponModel()
    {
        if (_weaponTemplate != null || _weaponFailure != null) return;
        try
        {
            _weaponTemplate = LoadWeaponTemplate(out _ownedWeaponBundle);
            foreach (var renderer in _weaponTemplate.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = SharedMesh(renderer);
                if (mesh == null || MeshData.ContainsKey(mesh)) continue;
                Vector3[] vertices, normals;
                try { vertices = mesh.vertices; normals = mesh.normals; }
                catch (Exception e) { Debug.Log(Tag + "MESHDATA mesh '" + mesh.name + "' vertices unreadable: " + e.Message); continue; }
                Debug.Log(Tag + "MESHDATA mesh '" + mesh.name + "' isReadable=" + mesh.isReadable + " vertices=" + vertices.Length
                    + " normals=" + normals.Length + " copied at frame " + Time.frameCount);
                if (vertices.Length > 0) MeshData[mesh] = new[] { vertices, normals };
            }
        }
        catch (Exception e) { _weaponFailure = ExceptionDispatchInfo.Capture(e); }
    }

    private static Mesh SharedMesh(Renderer renderer)
    {
        var filter = renderer.GetComponent<MeshFilter>();
        var skinned = renderer as SkinnedMeshRenderer;
        return filter != null ? filter.sharedMesh : skinned != null ? skinned.sharedMesh : null;
    }

    private static GameObject LoadWeaponTemplate(out AssetBundle ownedBundle)
    {
        ownedBundle = null;
        string path = BlacksiteMovingRifleChecks.Argument("-f2WeaponBundlePath");
        Check(!string.IsNullOrWhiteSpace(path),
            "#874 S3.2: -f2WeaponBundlePath '<not supplied>' must name the real MX16A4 bundle.");
        try { path = Path.GetFullPath(path); }
        catch (Exception e) { throw new Exception("#874 S3.2: -f2WeaponBundlePath '" + path + "' is invalid: " + e.Message, e); }
        Check(File.Exists(path), "#874 S3.2: -f2WeaponBundlePath '" + path + "' does not exist.");
        try
        {
            // Unity exposes the loaded bundle name, not its source path. Reuse that filename
            // identity when an earlier native check has already loaded the requested bundle.
            string bundleName = Path.GetFileName(path);
            AssetBundle bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b =>
                string.Equals(b.name, bundleName, StringComparison.OrdinalIgnoreCase));
            if (bundle == null) bundle = ownedBundle = AssetBundle.LoadFromFile(path);
            Check(bundle != null, "Unity could not load the bundle.");
            string[] names = bundle.GetAllAssetNames();
            Debug.Log(Tag + "MODEL bundle='" + path + "' source=" + (ownedBundle != null ? "loaded here" : "reused")
                + " assets=" + names.Length + " [" + string.Join(" | ", names.Take(60).ToArray()) + "]");
            // The bundle is built with custom addresses rather than asset paths, so every entry is
            // offered to LoadAsset<GameObject> instead of filtering on a .prefab suffix.
            var ordered = names.OrderByDescending(n => n.IndexOf("world", StringComparison.OrdinalIgnoreCase) >= 0)
                .ThenByDescending(n => n.IndexOf("mx16", StringComparison.OrdinalIgnoreCase) >= 0);
            GameObject asset = null; string chosen = null;
            foreach (string name in ordered)
            {
                GameObject candidate = null;
                try { candidate = bundle.LoadAsset<GameObject>(name); }
                catch (Exception e) { Debug.Log(Tag + "MODEL asset '" + name + "' load threw: " + e.Message); }
                Debug.Log(Tag + "MODEL asset '" + name + "' isGameObject=" + (candidate != null));
                if (candidate == null) continue;
                int missing = candidate.GetComponentsInChildren<Transform>(true).Sum(t => t.GetComponents<Component>().Count(c => c == null));
                var renderers = candidate.GetComponentsInChildren<Renderer>(true);
                Debug.Log(Tag + "MODEL prefab=" + name + " renderers=" + renderers.Length + " missingScripts=" + missing);
                if (missing > 0 || renderers.Length == 0) continue;
                asset = candidate; chosen = name; break;
            }
            Check(asset != null, "The bundle has no usable GameObject with a renderer and no missing scripts.");
            modelSource = "real MX16A4 world model " + chosen + " from " + path;
            return asset;
        }
        catch (Exception e)
        {
            throw new Exception("#874 S3.2: -f2WeaponBundlePath '" + path
                + "' could not supply a usable MX16A4 model: " + e.Message, e);
        }
    }

    private static Transform AttachWeapon(Transform weaponRoot, GameObject template)
    {
        GameObject model = UnityEngine.Object.Instantiate(template, weaponRoot, false);
        model.name = "FixtureHostedWeapon";
        model.transform.localPosition = (Vector3)AccessTools.Field(_tuningType, "HostedWeaponLocalPosition").GetValue(null);
        model.transform.localRotation = Quaternion.Euler((Vector3)AccessTools.Field(_tuningType, "HostedWeaponLocalEuler").GetValue(null));
        model.transform.localScale = Vector3.one * (float)AccessTools.Field(_tuningType, "HostedWeaponUniformScale").GetValue(null);
        return model.transform;
    }

    // ---------------------------------------------------------------- the grip frame
    // #874 S3.2 R3. The frame the support hand is set from, derived from the weapon's own geometry
    // rather than from either measured palm (S3.1 showed production and clip 178.68 deg apart, so
    // neither is a grip). The handguard cross-section is taken from the mesh vertices inside a
    // 40 mm slab centred on SupportPalm.z = 0.202; its XY box centre is the section axis at that
    // depth. The outward contact direction is the radial from that axis to SupportPalm, which
    // already carries where on the section the palm sits, so no invented roll is needed; the palm
    // normal is its negation (into the weapon), the thumb axis is the muzzle direction +Z projected
    // off the normal, and the finger long axis is cross(palmNormal, thumb) - the left-hand triad,
    // since for a left hand pointing its fingers f with palm normal p the thumb is cross(f, p).
    // At least eight readable slab vertices are required; bounds cannot substitute for the mesh. The
    // vertices are the copy PrefetchWeaponModel took of this same shared mesh before the first frame;
    // a mesh it could not copy is read live, which yields nothing once a frame has played.
    private static void MeasureGripFrame(Actor actor)
    {
        GripKnown = false; GripSource = "unmeasured";
        var slab = new Bounds(); bool first = true; int sampled = 0, total = 0;
        Vector3 meshNormal = Vector3.zero; int meshNormalCount = 0;
        foreach (var renderer in actor.Model.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = SharedMesh(renderer);
            if (mesh == null) continue;
            Vector3[] vertices = null, normals = null;
            if (MeshData.TryGetValue(mesh, out var copied)) { vertices = copied[0]; normals = copied[1]; }
            else
            {
                try { vertices = mesh.vertices; normals = mesh.normals; }
                catch (Exception e) { Debug.Log(Tag + "GRIPFRAME mesh '" + mesh.name + "' vertices unreadable: " + e.Message); continue; }
            }
            if (vertices == null || vertices.Length == 0) { Debug.Log(Tag + "GRIPFRAME mesh '" + mesh.name + "' has no readable vertices"); continue; }
            total += vertices.Length;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = actor.Model.InverseTransformPoint(renderer.transform.TransformPoint(vertices[i]));
                if (Mathf.Abs(p.z - _supportPalm.z) > GripSlabHalfDepth) continue;
                if (first) { slab = new Bounds(p, Vector3.zero); first = false; } else slab.Encapsulate(p);
                sampled++;
                if (normals == null || i >= normals.Length) continue;
                if (Vector3.Distance(p, _supportPalm) > .04f) continue;
                Vector3 n = actor.Model.InverseTransformDirection(renderer.transform.TransformDirection(normals[i]));
                if (n.sqrMagnitude < 1e-6f) continue;
                meshNormal += n.normalized; meshNormalCount++;
            }
        }
        if (first || sampled < 8)
        {
            GripSource = "unavailable: " + sampled + " readable slab vertices";
            Expect(false, "(c) peer=" + actor.Peer + " real model handguard slab requires at least 8 readable vertices; found "
                + sampled + " of " + total + " within " + F(GripSlabHalfDepth) + " m of z=" + F4(_supportPalm.z));
            return;
        }
        Vector3 centre = slab.center;
        GripSource = "mesh slab, " + sampled + " of " + total + " vertices within " + F(GripSlabHalfDepth) + " m of z=" + F4(_supportPalm.z);
        Vector3 radial = new Vector3(_supportPalm.x - centre.x, _supportPalm.y - centre.y, 0f);
        if (radial.sqrMagnitude < 1e-8f) radial = Vector3.left;
        radial = radial.normalized;
        GripNormal = -radial;
        GripThumb = Vector3.ProjectOnPlane(Vector3.forward, GripNormal).normalized;
        GripFingers = Vector3.Cross(GripNormal, GripThumb).normalized;
        GripKnown = true;
        Vector3 averaged = meshNormalCount > 0 ? (meshNormal / meshNormalCount) : Vector3.zero;
        Debug.Log(Tag + "GRIPFRAME peer=" + actor.Peer + " source=" + GripSource
            + " slabCentre=" + V(slab.center) + " slabSize=" + V(slab.size)
            + " supportPalm=" + V(_supportPalm) + " radialOutward=" + V(radial)
            + " gripPalmNormal=" + V(GripNormal) + " gripThumbAxis=" + V(GripThumb) + " gripFingerAxis=" + V(GripFingers)
            + " normalVsModelX=" + F(Vector3.Angle(GripNormal, Vector3.right))
            + " normalVsModelY=" + F(Vector3.Angle(GripNormal, Vector3.up))
            + " normalVsModelZ=" + F(Vector3.Angle(GripNormal, Vector3.forward))
            + " meshNormalSamples=" + meshNormalCount
            + " meshNormalAverage=" + (meshNormalCount > 0 ? V(averaged.normalized) : "none")
            + " meshNormalVsRadial=" + (meshNormalCount > 0 ? F(Vector3.Angle(averaged, radial)) : "-1"));
        // The runtime must carry exactly this frame. Absent fields are the pre-change baseline.
        Vector3 runtimeNormal, runtimeFingers;
        bool has = TryReadVector("GripPalmNormal", out runtimeNormal) & TryReadVector("GripFingerAxis", out runtimeFingers);
        Expect(has && Vector3.Angle(runtimeNormal, GripNormal) <= 2f && Vector3.Angle(runtimeFingers, GripFingers) <= 2f,
            "(c) BlacksiteRiflePose must expose the measured grip frame: expected palm normal " + V(GripNormal)
            + " and finger axis " + V(GripFingers) + ", found "
            + (has ? V(runtimeNormal) + " and " + V(runtimeFingers) : "no GripPalmNormal/GripFingerAxis constants"));
    }

    private static bool TryReadVector(string field, out Vector3 value)
    {
        value = Vector3.zero;
        var info = AccessTools.Field(_rifleType, field);
        if (info == null || info.FieldType != typeof(Vector3)) return false;
        value = (Vector3)info.GetValue(null);
        return true;
    }

    // ---------------------------------------------------------------- actor
    private static Actor Build(GameObject prefab, byte loadout, bool authority)
    {
        server = authority;
        var actor = new Actor { Loadout = loadout == 1 ? "baton" : "rifle", Peer = authority ? "host" : "client" };
        actor.Root = UnityEngine.Object.Instantiate(prefab);
        Objects.Add(actor.Root);
        actor.Root.name = "ProbeSoldier_" + actor.Loadout + "_" + actor.Peer;
        actor.Root.transform.position = new Vector3(0f, 0f, 900f + Objects.Count * 8f);
        actor.Root.transform.rotation = Quaternion.identity;
        foreach (var behaviour in actor.Root.GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour != null) behaviour.enabled = false;
        actor.Soldier = (EnemyAI)actor.Root.AddComponent(_soldierType);

        var spawn = Activator.CreateInstance(_stateType);
        AccessTools.Field(_stateType, "IsConfigured").SetValue(spawn, true);
        AccessTools.Field(_stateType, "Equipment").SetValue(spawn, loadout);
        AccessTools.Field(_stateType, "Health").SetValue(spawn, 4);
        AccessTools.Field(_stateType, "MemberIndex").SetValue(spawn, Objects.Count);
        Set(Get(actor.Soldier, "_spawnState"), "m_InternalValue", spawn);
        Set(actor.Soldier, "_initialized", true);

        var bindArgs = new object[] { actor.Root, null, null };
        Check((bool)AccessTools.Method(_rigType, "TryBind").Invoke(null, bindArgs), "authored rig contract: " + bindArgs[2]);
        actor.Rig = bindArgs[1];
        Check((bool)AccessTools.Property(_rigType, "IsValid").GetValue(actor.Rig),
            actor.Loadout + " " + actor.Peer + ": the authored rig binding is valid");
        actor.WeaponRoot = (Transform)AccessTools.Property(_rigType, "WeaponRoot").GetValue(actor.Rig);
        actor.Muzzle = (Transform)AccessTools.Property(_rigType, "Muzzle").GetValue(actor.Rig);
        _rigApply.Invoke(actor.Soldier, new[] { actor.Rig });
        actor.Animator = (Animator)Prop(actor.Rig, "Animator");
        Check(actor.Animator != null, "the visual root carries an Animator");
        actor.Animator.enabled = true;
        actor.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        _aimHelper.Invoke(actor.Soldier, null);
        _combat.Invoke(actor.Soldier, null);
        actor.Aim = Get(actor.Soldier, "_aimPose");
        Check(actor.Aim != null, "the production aim pose helper is on the animator object");
        actor.Human = actor.Animator.avatar != null && actor.Animator.avatar.isHuman;
        return actor;
    }

    private static Side BuildSide(Actor actor, bool left)
    {
        var a = actor.Animator;
        var side = new Side
        {
            Name = left ? "L" : "R",
            Fingers = left ? LeftFingers : RightFingers,
            Upper = a.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm),
            Fore = a.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
            Hand = a.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand),
            Middle = a.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal),
            Index = a.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal),
            Little = a.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal),
            Thumb = a.GetBoneTransform(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal)
        };
        Check(side.Hand != null && side.Fore != null && side.Upper != null, "the avatar maps the " + side.Name + " arm chain");
        Check(side.Middle != null, "the avatar maps the " + side.Name + " middle proximal, the solver's own palm reference");
        side.BindRel = Quaternion.Inverse(side.Fore.rotation) * side.Hand.rotation;
        Vector3 palm = PalmNormal(side);
        side.PalmLocal = side.Hand.InverseTransformDirection(palm);
        side.T = side.Fore.InverseTransformDirection((side.Hand.position - side.Fore.position).normalized);
        side.Fa = Vector3.ProjectOnPlane(side.Fore.InverseTransformDirection(palm), side.T).normalized;
        side.D = Vector3.Cross(side.T, side.Fa).normalized;
        Debug.Log(Tag + "BIND peer=" + actor.Peer + " side=" + side.Name + " T=" + V(side.T) + " F=" + V(side.Fa) + " D=" + V(side.D)
            + " palmLocal=" + V(side.PalmLocal) + " palmInRoot=" + V(actor.Root.transform.InverseTransformDirection(palm))
            + " elbowBend=" + F(Vector3.Angle(side.Fore.position - side.Upper.position, side.Hand.position - side.Fore.position))
            + " elbowPlane=" + V(BendPlane(actor, side))
            + " upperLen=" + F4(Vector3.Distance(side.Upper.position, side.Fore.position))
            + " foreLen=" + F4(Vector3.Distance(side.Fore.position, side.Hand.position))
            + " curls=[" + Curls(side) + "]");
        return side;
    }

    private static Vector3 PalmNormal(Side side)
    {
        Transform a = side.Index != null ? side.Index : side.Middle;
        Transform b = side.Little != null ? side.Little : side.Thumb;
        if (a == null || b == null) return side.Hand.up;
        Vector3 n = Vector3.Cross((a.position - side.Hand.position).normalized, (b.position - side.Hand.position).normalized).normalized;
        return side.Name == "R" ? -n : n;
    }

    private static Vector3 BendPlane(Actor actor, Side side)
    {
        Vector3 chord = side.Hand.position - side.Upper.position;
        if (chord.sqrMagnitude < 1e-8f) return Vector3.zero;
        Vector3 offset = Vector3.ProjectOnPlane(side.Fore.position - side.Upper.position, chord.normalized);
        if (offset.sqrMagnitude < 1e-10f) return Vector3.zero;
        return actor.Root.transform.InverseTransformDirection(offset.normalized);
    }

    private static void Wrist(Side side, out float flex, out float dev, out float twist)
    {
        Quaternion rel = Quaternion.Inverse(side.Fore.rotation) * side.Hand.rotation;
        Quaternion d = rel * Quaternion.Inverse(side.BindRel);
        Vector3 ra = new Vector3(d.x, d.y, d.z);
        Vector3 projected = Vector3.Project(ra, side.T);
        var twistQ = new Quaternion(projected.x, projected.y, projected.z, d.w);
        float norm = Mathf.Sqrt(twistQ.x * twistQ.x + twistQ.y * twistQ.y + twistQ.z * twistQ.z + twistQ.w * twistQ.w);
        twistQ = norm < 1e-6f ? Quaternion.identity
            : new Quaternion(twistQ.x / norm, twistQ.y / norm, twistQ.z / norm, twistQ.w / norm);
        Quaternion swing = d * Quaternion.Inverse(twistQ);
        twist = Signed(twistQ, side.T);
        swing.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        Vector3 v = axis.normalized * angle;
        flex = Vector3.Dot(v, side.D);
        dev = Vector3.Dot(v, side.Fa);
    }

    private static float Signed(Quaternion q, Vector3 axis)
    {
        q.ToAngleAxis(out float angle, out Vector3 a);
        if (angle > 180f) angle -= 360f;
        return Vector3.Dot(a.normalized, axis) < 0f ? -angle : angle;
    }

    // ---------------------------------------------------------------- snapshots
    private static Snap Sample(Actor actor)
    {
        var s = new Snap();
        if (actor.Human)
            for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
            {
                Transform bone = actor.Animator.GetBoneTransform((HumanBodyBones)i);
                if (bone == null) continue;
                s.Mapped[i] = true; s.Pos[i] = bone.position; s.Rot[i] = bone.rotation;
            }
        s.RootPos = actor.Root.transform.position; s.RootRot = actor.Root.transform.rotation;
        if (actor.WeaponRoot != null) { s.WeaponRootPos = actor.WeaponRoot.position; s.WeaponRootRot = actor.WeaponRoot.rotation; }
        if (actor.Muzzle != null) { s.MuzzlePos = actor.Muzzle.position; s.MuzzleFwd = actor.Muzzle.forward; }
        if (actor.Model != null)
        {
            s.ModelPos = actor.Model.position; s.ModelRot = actor.Model.rotation;
            s.ModelRight = actor.Model.right; s.ModelUp = actor.Model.up; s.ModelFwd = actor.Model.forward;
            s.SupportWorld = actor.Model.TransformPoint(_supportPalm);
            s.DominantWorld = actor.Model.TransformPoint(_dominantPalm);
        }
        if (actor.Left != null) s.LeftPalm = Palm(actor.Left);
        if (actor.Right != null) s.RightPalm = Palm(actor.Right);
        return s;
    }

    // The solver's own palm definition (BlacksiteRiflePose.Palm), reproduced so the reported gaps
    // are the distances SupportError and DominantError are actually computed from.
    private static Vector3 Palm(Side side)
        => side.Middle == null ? side.Hand.position : Vector3.Lerp(side.Hand.position, side.Middle.position, .5f);

    // Bones are restored parent-before-child, because HumanBodyBones puts UpperChest after the
    // shoulders it parents and a naive enum-order write would drag every child with it.
    private static void BuildRestoreOrder(Actor actor)
    {
        var pairs = new List<KeyValuePair<int, int>>();
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
        {
            Transform bone = actor.Animator.GetBoneTransform((HumanBodyBones)i);
            if (bone == null) continue;
            int depth = 0;
            for (Transform walk = bone; walk != null; walk = walk.parent) depth++;
            pairs.Add(new KeyValuePair<int, int>(i, depth));
        }
        _restoreOrder = pairs.OrderBy(p => p.Value).Select(p => p.Key).ToArray();
    }

    private static void Restore(Actor actor, Snap s)
    {
        if (!actor.Human) return;
        for (int index = 0; index < _restoreOrder.Length; index++)
        {
            int i = _restoreOrder[index];
            if (!s.Mapped[i]) continue;
            Transform bone = actor.Animator.GetBoneTransform((HumanBodyBones)i);
            if (bone == null) continue;
            bone.position = s.Pos[i]; bone.rotation = s.Rot[i];
        }
        if (actor.WeaponRoot != null) { actor.WeaponRoot.position = s.WeaponRootPos; actor.WeaponRoot.rotation = s.WeaponRootRot; }
    }

    // ---------------------------------------------------------------- logging one capture
    private static void Log(Actor actor, string label, Snap raw, Snap solved, float aimWeight, float carryWeight,
        float supportWeight, float supportError, float dominantError, string extra)
    {
        captures++;
        var state = actor.Animator.GetCurrentAnimatorStateInfo(0);
        string clips = string.Join("+", actor.Animator.GetCurrentAnimatorClipInfo(0)
            .Select(c => c.clip == null ? "?" : c.clip.name).ToArray());
        Debug.Log(Tag + "CAP loadout=" + actor.Loadout + " peer=" + actor.Peer + " label=" + label
            + " stateHash=" + state.shortNameHash + " clips=" + (clips.Length == 0 ? "none" : clips)
            + " nt=" + F4(state.normalizedTime) + " aimLayer=" + Prop(actor.Aim, "AimLayerIndex")
            + " aimW=" + F4(aimWeight) + " carryW=" + F4(carryWeight)
            + " avatar=" + (actor.Animator.avatar == null ? "none" : actor.Animator.avatar.name) + " human=" + actor.Human
            + " owner=" + _handOwner.GetValue(actor.Soldier) + " sw=" + F4(supportWeight)
            + " supErr=" + F4(supportError) + " domErr=" + F4(dominantError)
            + " fire=" + Prop(actor.Aim, "FireReadiness") + " ik=" + Prop(actor.Aim, "IkPassObserved")
            + " " + LayerState(actor, actor.Animator.GetLayerIndex("Aim"), "aim")
            + " " + LayerState(actor, actor.Animator.GetLayerIndex("Carry"), "carry")
            + " carrying=" + actor.Animator.GetBool("Carrying") + RuntimeResiduals(actor)
            + (string.IsNullOrEmpty(extra) ? string.Empty : " " + extra));
        if (actor.Left != null) LogHand(actor, label, actor.Left, raw, solved);
        if (actor.Right != null) LogHand(actor, label, actor.Right, raw, solved);
        LogWeapon(actor, label, raw, solved);
        Emit(actor, label, "raw", raw); Emit(actor, label, "solved", solved);
    }

    // The skeleton is put back on each stored snapshot so raw and solved are the same measurement
    // taken by the same code on two skeleton states.
    private static void LogHand(Actor actor, string label, Side side, Snap raw, Snap solved)
    {
        Restore(actor, raw);
        Wrist(side, out float rf, out float rd, out float rt);
        Vector3 rPlane = BendPlane(actor, side);
        float rBend = Vector3.Angle(side.Fore.position - side.Upper.position, side.Hand.position - side.Fore.position);
        Vector3 rPalm = PalmNormal(side);
        Vector3 rHandPos = side.Hand.position; Quaternion rHandRot = side.Hand.rotation;
        Quaternion rRel = Quaternion.Inverse(side.Fore.rotation) * side.Hand.rotation;
        Vector3 rFinger = (side.Middle.position - side.Hand.position).normalized;
        string rCurls = Curls(side);
        Restore(actor, solved);
        Wrist(side, out float sf, out float sd, out float st);
        Vector3 sPlane = BendPlane(actor, side);
        float sBend = Vector3.Angle(side.Fore.position - side.Upper.position, side.Hand.position - side.Fore.position);
        Vector3 sPalm = PalmNormal(side);
        Quaternion sRel = Quaternion.Inverse(side.Fore.rotation) * side.Hand.rotation;
        Vector3 sFinger = (side.Middle.position - side.Hand.position).normalized;
        string sCurls = Curls(side);
        var metrics = side.Name == "L" ? LeftMetrics : RightMetrics;
        metrics.RawVsBind = Quaternion.Angle(rRel, side.BindRel);
        metrics.RawFlex = rf; metrics.RawDev = rd; metrics.RawTwist = rt;
        metrics.SolFlex = sf; metrics.SolDev = sd; metrics.SolTwist = st;
        metrics.RawBend = rBend; metrics.SolBend = sBend;
        metrics.PlaneTurn = Angle(rPlane, sPlane);
        metrics.HandMoved = Vector3.Distance(rHandPos, side.Hand.position);
        metrics.RawHandPos = rHandPos; metrics.SolHandPos = side.Hand.position;
        metrics.SolPalmInModel = actor.Model == null ? Vector3.zero : actor.Model.InverseTransformDirection(sPalm);
        metrics.PalmVsGrip = actor.Model == null || !GripKnown ? -1f : Angle(metrics.SolPalmInModel, GripNormal);
        metrics.MinProximalCurl = Mathf.Min(ProximalCurl(side, 1), ProximalCurl(side, 2));
        Debug.Log(Tag + "WRIST loadout=" + actor.Loadout + " peer=" + actor.Peer + " label=" + label + " side=" + side.Name
            + " rawFlex=" + F(rf) + " rawDev=" + F(rd) + " rawTwist=" + F(rt)
            + " solFlex=" + F(sf) + " solDev=" + F(sd) + " solTwist=" + F(st)
            + " dFlex=" + F(sf - rf) + " dDev=" + F(sd - rd) + " dTwist=" + F(st - rt)
            + " handMoved=" + F4(Vector3.Distance(rHandPos, side.Hand.position))
            + " handRotDelta=" + F(Quaternion.Angle(rHandRot, side.Hand.rotation))
            + " rawElbowBend=" + F(rBend) + " solElbowBend=" + F(sBend)
            + " rawElbowPlane=" + V(rPlane) + " solElbowPlane=" + V(sPlane)
            + " elbowPlaneTurned=" + F(Angle(rPlane, sPlane))
            + " rawHandPos=" + V(rHandPos) + " solHandPos=" + V(side.Hand.position)
            + " rawHandRot=" + Q(rHandRot) + " solHandRot=" + Q(side.Hand.rotation)
            + " bindHandInForearm=" + Q(side.BindRel) + " rawHandInForearm=" + Q(rRel) + " solHandInForearm=" + Q(sRel)
            + " rawVsBindDeg=" + F(Quaternion.Angle(rRel, side.BindRel)) + " solVsBindDeg=" + F(Quaternion.Angle(sRel, side.BindRel)));
        Debug.Log(Tag + "PALM loadout=" + actor.Loadout + " peer=" + actor.Peer + " label=" + label + " side=" + side.Name
            + " rawNormal=" + V(rPalm) + " solNormal=" + V(sPalm)
            + " rawVsModelRight=" + F(Angle(rPalm, raw.ModelRight)) + " rawVsModelUp=" + F(Angle(rPalm, raw.ModelUp))
            + " rawVsModelFwd=" + F(Angle(rPalm, raw.ModelFwd))
            + " solVsModelRight=" + F(Angle(sPalm, solved.ModelRight)) + " solVsModelUp=" + F(Angle(sPalm, solved.ModelUp))
            + " solVsModelFwd=" + F(Angle(sPalm, solved.ModelFwd))
            + " normalTurned=" + F(Angle(rPalm, sPalm))
            // The frame S3.2 has to author against: the palm normal, the finger direction and the
            // palm point, all in the weapon model's own local axes, at this exact capture.
            + " solPalmNormalInModel=" + (actor.Model == null ? "none" : V(actor.Model.InverseTransformDirection(sPalm)))
            + " solFingerDirInModel=" + (actor.Model == null ? "none" : V(actor.Model.InverseTransformDirection(sFinger)))
            + " solPalmPointInModel=" + (actor.Model == null ? "none" : V(actor.Model.InverseTransformPoint(Palm(side))))
            + " rawPalmNormalInModel=" + (actor.Model == null ? "none" : V(Quaternion.Inverse(raw.ModelRot) * rPalm))
            + " rawFingerDirInModel=" + (actor.Model == null ? "none" : V(Quaternion.Inverse(raw.ModelRot) * rFinger))
            + " gripNormalInModel=" + (GripKnown ? V(GripNormal) : "unmeasured")
            + " solPalmVsGripNormal=" + F(metrics.PalmVsGrip)
            + " solFingerVsGripFingers=" + (actor.Model == null || !GripKnown ? "-1"
                : F(Angle(actor.Model.InverseTransformDirection(sFinger), GripFingers))));
        Debug.Log(Tag + "FINGER loadout=" + actor.Loadout + " peer=" + actor.Peer + " label=" + label + " side=" + side.Name
            + " raw=[" + rCurls + "] solved=[" + sCurls + "]");
    }

    // Report each named layer after the production weight writers have run.
    private static string LayerState(Actor actor, int layer, string name)
    {
        if (layer < 0 || layer >= actor.Animator.layerCount) return name + "Layer=absent";
        var info = actor.Animator.GetCurrentAnimatorStateInfo(layer);
        string clips = string.Join("+", actor.Animator.GetCurrentAnimatorClipInfo(layer)
            .Select(c => c.clip == null ? "?" : c.clip.name).ToArray());
        return name + "Layer=" + actor.Animator.GetLayerName(layer) + " " + name + "W=" + F4(actor.Animator.GetLayerWeight(layer))
            + " " + name + "State=" + info.shortNameHash + " " + name + "Clips=" + (clips.Length == 0 ? "none" : clips)
            + " " + name + "Nt=" + F4(info.normalizedTime);
    }

    private static float Angle(Vector3 a, Vector3 b)
        => a.sqrMagnitude < 1e-8f || b.sqrMagnitude < 1e-8f ? -1f : Vector3.Angle(a, b);

    // Every mapped finger bone: curl between parent->bone and bone->child, plus its local Euler.
    // Unmapped bones are named, so the grip reference S3.2 needs is honest about its coverage.
    private static string Curls(Side side)
    {
        var parts = new List<string>();
        for (int f = 0; f < side.Fingers.Length; f++)
        {
            var chain = side.Fingers[f];
            for (int i = 0; i < chain.Length; i++)
            {
                Transform bone = BoneOf(chain[i]);
                if (bone == null) { parts.Add(FingerNames[f] + i + "=unmapped"); continue; }
                Transform parent = i == 0 ? side.Hand : BoneOf(chain[i - 1]);
                Transform child = i + 1 < chain.Length ? BoneOf(chain[i + 1]) : null;
                if (child == null && bone.childCount > 0) child = bone.GetChild(0);
                float curl = parent == null || child == null ? -1f
                    : Vector3.Angle(bone.position - parent.position, child.position - bone.position);
                parts.Add(FingerNames[f] + i + "=" + F(curl) + "/" + V(bone.localEulerAngles));
            }
        }
        return string.Join(" ", parts.ToArray());
    }

    private static Transform BoneOf(HumanBodyBones bone) => _boneOwner == null ? null : _boneOwner.GetBoneTransform(bone);

    // The proximal curl of one finger on the pose the skeleton currently stands in: the angle
    // between hand->proximal and proximal->intermediate. #874 S3.2 R5 reads index and middle to
    // decide whether any state renders an open support hand once the Carry override is off.
    private static float ProximalCurl(Side side, int finger)
    {
        if (finger < 0 || finger >= side.Fingers.Length) return -1f;
        Transform proximal = BoneOf(side.Fingers[finger][0]), intermediate = BoneOf(side.Fingers[finger][1]);
        if (proximal == null || intermediate == null || side.Hand == null) return -1f;
        return Vector3.Angle(proximal.position - side.Hand.position, intermediate.position - proximal.position);
    }

    private static void LogWeapon(Actor actor, string label, Snap raw, Snap solved)
    {
        Debug.Log(Tag + "WEAPON loadout=" + actor.Loadout + " peer=" + actor.Peer + " label=" + label
            + " rawRootPos=" + V(raw.WeaponRootPos) + " rawRootRot=" + Q(raw.WeaponRootRot)
            + " solRootPos=" + V(solved.WeaponRootPos) + " solRootRot=" + Q(solved.WeaponRootRot)
            + " rawModelPos=" + V(raw.ModelPos) + " solModelPos=" + V(solved.ModelPos)
            + " rawModelRot=" + Q(raw.ModelRot) + " solModelRot=" + Q(solved.ModelRot)
            + " rawMuzzle=" + V(raw.MuzzlePos) + " rawMuzzleFwd=" + V(raw.MuzzleFwd)
            + " solMuzzle=" + V(solved.MuzzlePos) + " solMuzzleFwd=" + V(solved.MuzzleFwd)
            + " rawSupportGap=" + F4(Vector3.Distance(raw.LeftPalm, raw.SupportWorld))
            + " solSupportGap=" + F4(Vector3.Distance(solved.LeftPalm, solved.SupportWorld))
            + " rawDominantGap=" + F4(Vector3.Distance(raw.RightPalm, raw.DominantWorld))
            + " solDominantGap=" + F4(Vector3.Distance(solved.RightPalm, solved.DominantWorld))
            + " weaponMoved=" + F4(Vector3.Distance(raw.WeaponRootPos, solved.WeaponRootPos)));
    }

    private static void Emit(Actor actor, string label, string phase, Snap s)
    {
        jsonEntries++;
        if (Json.Length > 1) Json.Append(",");
        Json.Append("\n{\"loadout\":\"").Append(actor.Loadout).Append("\",\"peer\":\"").Append(actor.Peer)
            .Append("\",\"label\":\"").Append(label).Append("\",\"phase\":\"").Append(phase)
            .Append("\",\"root\":{\"p\":").Append(JV(s.RootPos)).Append(",\"r\":").Append(JQ(s.RootRot))
            .Append("},\"weapon\":{\"root\":").Append(JV(s.WeaponRootPos)).Append(",\"rootRot\":").Append(JQ(s.WeaponRootRot))
            .Append(",\"model\":").Append(JV(s.ModelPos)).Append(",\"modelRot\":").Append(JQ(s.ModelRot))
            .Append(",\"muzzle\":").Append(JV(s.MuzzlePos)).Append(",\"muzzleFwd\":").Append(JV(s.MuzzleFwd))
            .Append(",\"supportPalm\":").Append(JV(s.SupportWorld)).Append(",\"dominantPalm\":").Append(JV(s.DominantWorld))
            .Append(",\"leftPalm\":").Append(JV(s.LeftPalm)).Append(",\"rightPalm\":").Append(JV(s.RightPalm))
            .Append("},\"bones\":{");
        bool first = true;
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
        {
            if (!s.Mapped[i]) continue;
            if (!first) Json.Append(",");
            first = false;
            Json.Append("\"").Append(((HumanBodyBones)i).ToString()).Append("\":[")
                .Append(F4(s.Pos[i].x)).Append(",").Append(F4(s.Pos[i].y)).Append(",").Append(F4(s.Pos[i].z)).Append(",")
                .Append(F4(s.Rot[i].x)).Append(",").Append(F4(s.Rot[i].y)).Append(",")
                .Append(F4(s.Rot[i].z)).Append(",").Append(F4(s.Rot[i].w)).Append("]");
        }
        Json.Append("}}");
    }

    private static void WriteJson()
    {
        Json.Append("\n]\n");
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../s32-evidence"));
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "poses.json");
        File.WriteAllText(file, Json.ToString());
        Debug.Log(Tag + "JSON entries=" + jsonEntries + " bytes=" + Json.Length + " path=" + file);
    }

    // ---------------------------------------------------------------- driving
    private sealed class Sweep
    {
        internal Actor Actor;
        internal string Label;
        internal bool Aiming;
        internal float[] Marks;
        internal bool ByTime;
        internal int Frames;
        internal string Extra = string.Empty;
        internal Snap LastRaw, LastSolved;
        internal float MaxSupportWeight, MinSupportWeight = 2f;
        internal float LastRightDelta, MaxRightDelta;
        internal int ReleaseFrame = -1;
        // #874 S3.2. Grip marks a Weapon-owned steady state whose settled captures must satisfy the
        // grip contract; Transition marks an ownership change whose per-frame support travel is
        // bounded. MaxSolverStep is the frame-to-frame change in the distance the solve moves the
        // support hand away from the clip pose, which is the quantity that popped 0.632 m in S3.1.
        internal bool Grip, Transition;
        internal float MaxSolverStep, LastCarryWeight = -1f, MaxLateCarryWeight = -1f, MinLateSupportWeight = 2f;
        internal float MinLeftProximalCurl = 999f, MinRightProximalCurl = 999f;
        internal int LateFrames;
        // #1271 S6 (a): a reading on every solved frame, for rows the capture marks are too sparse for.
        internal Action<int, Snap, Snap> OnFrame;
    }

    private static void Step(Sweep run)
    {
        var actor = run.Actor;
        var marks = new List<float>(run.Marks ?? new float[0]);
        int next = 0;
        float clock = 0f;
        Quaternion previousRight = actor.Right != null ? actor.Right.Hand.rotation : Quaternion.identity;
        for (int frame = 0; frame < run.Frames; frame++)
        {
            try { _equipment.Invoke(actor.Soldier, null); }
            catch (Exception e) { Debug.Log(Tag + "UNRESOLVED equipment presentation: " + (e.InnerException ?? e).Message); }
            _driveAim.Invoke(actor.Soldier, new object[] { run.Aiming, Dt });
            actor.Animator.Update(Dt);
            Snap raw = Sample(actor);
            _evaluate.Invoke(actor.Aim, new object[] { Dt });
            Snap solved = Sample(actor);
            clock += Dt;
            float sw = SupportWeight(actor);
            run.MaxSupportWeight = Mathf.Max(run.MaxSupportWeight, sw);
            run.MinSupportWeight = Mathf.Min(run.MinSupportWeight, sw);
            if (run.ReleaseFrame < 0 && sw <= 0.0001f && frame > 0) run.ReleaseFrame = frame;
            if (actor.Right != null)
            {
                float delta = Quaternion.Angle(previousRight, actor.Right.Hand.rotation);
                previousRight = actor.Right.Hand.rotation;
                run.LastRightDelta = delta;
                if (frame >= 10) run.MaxRightDelta = Mathf.Max(run.MaxRightDelta, delta);
            }
            run.LastRaw = raw; run.LastSolved = solved;
            run.OnFrame?.Invoke(frame, raw, solved);
            // #874 S3.2: the solve's own support displacement, frame to frame. A fixture-side
            // Animator.Play teleports the clip pose, so the frame after one is not a production
            // event and is excluded; every ownership change the probe drives happens without one.
            int leftHand = (int)HumanBodyBones.LeftHand;
            if (raw.Mapped[leftHand] && solved.Mapped[leftHand])
            {
                if (_lastSupportSampled && !_skipNextStep)
                {
                    float rendered = Vector3.Distance(_lastSolvedHand, solved.Pos[leftHand]);
                    float clip = Vector3.Distance(_lastRawHand, raw.Pos[leftHand]);
                    // What a viewer would see as a pop: how much further the rendered hand travelled
                    // in this frame than the clip's own hand did. A fast clip (a death fall) moves
                    // both and is not a pop; a solve switching on moves only the rendered one.
                    run.MaxSolverStep = Mathf.Max(run.MaxSolverStep, Mathf.Max(0f, rendered - clip));
                }
                _lastRawHand = raw.Pos[leftHand]; _lastSolvedHand = solved.Pos[leftHand];
                _lastSupportSampled = true;
                _skipNextStep = false;
            }
            float carry = CarryWeight(actor);
            run.LastCarryWeight = carry;
            if (frame >= 8)
            {
                run.LateFrames++;
                run.MaxLateCarryWeight = Mathf.Max(run.MaxLateCarryWeight, carry);
                run.MinLateSupportWeight = Mathf.Min(run.MinLateSupportWeight, sw);
            }
            bool capture = next < marks.Count
                && (run.ByTime ? clock >= marks[next] : Crossed(actor, marks[next], frame));
            if (marks.Count == 0 && frame == run.Frames - 1) capture = true;
            if (!capture) continue;
            string suffix = next < marks.Count ? (run.ByTime ? "t=" + F(marks[next]) : "mark=" + F(marks[next])) : "end";
            string label = run.Label + " " + suffix;
            Log(actor, label, raw, solved, AimWeight(actor), carry, sw,
                SupportError(actor), DominantError(actor), run.Extra + " frame=" + frame + " clock=" + F(clock));
            if (run.Grip && frame >= 8) GripSample(actor, run, label, sw);
            if (next < marks.Count) next++;
        }
        if (marks.Count > 0 && next == 0)
            Debug.Log(Tag + "UNRESOLVED no capture mark was reached for " + run.Label);
        Debug.Log(Tag + "SWEEP peer=" + actor.Peer + " label=" + run.Label + " grip=" + run.Grip + " transition=" + run.Transition
            + " maxSolverStep=" + F4(run.MaxSolverStep) + " lastCarryW=" + F4(run.LastCarryWeight)
            + " maxLateCarryW=" + F4(run.MaxLateCarryWeight) + " minLateSupportW=" + F4(run.MinLateSupportWeight)
            + " minLeftProximalCurl=" + F(run.MinLeftProximalCurl) + " minRightProximalCurl=" + F(run.MinRightProximalCurl)
            + " minSupportW=" + F(run.MinSupportWeight) + " maxSupportW=" + F(run.MaxSupportWeight));
        if (run.Grip && run.LateFrames > 0)
        {
            Worst.Carry.Take(run.MaxLateCarryWeight, run.Label, true);
            Worst.SupportSettle.Take(run.MinLateSupportWeight, run.Label, false);
            Worst.Curl.Take(run.MinLeftProximalCurl, run.Label, false);
        }
        if (run.Transition) Worst.Step.Take(run.MaxSolverStep, run.Label, true);
    }

    // One reading per criterion per peer, kept at its worst state, so a defect that shows up in
    // every state is reported once and named by the state that shows it worst.
    private sealed class Extreme
    {
        internal float Value = float.NaN; internal string Label = "none";
        internal void Take(float value, string label, bool high)
        {
            if (value < -.5f || value > 998f) return;
            if (float.IsNaN(Value) || (high ? value > Value : value < Value)) { Value = value; Label = label; }
        }
        internal string Say() => F4(Value) + " in '" + Label + "'";
        internal string SayDeg() => F(Value) + " deg in '" + Label + "'";
    }

    private sealed class WorstCase
    {
        internal Extreme Carry = new Extreme(), SupportSettle = new Extreme(), Curl = new Extreme(), Step = new Extreme();
        internal Extreme RawBind = new Extreme(), Palm = new Extreme(), Support = new Extreme(), Dominant = new Extreme();
        internal Extreme Flex = new Extreme(), Deviation = new Extreme(), Twist = new Extreme();
        internal Extreme DominantPlane = new Extreme(), SupportPlane = new Extreme();
        internal int Settled;
    }
    private static WorstCase Worst = new WorstCase();

    private static void EmitGripAssertions(Actor actor)
    {
        string peer = actor.Peer + " rifle";
        Debug.Log(Tag + "WORST peer=" + actor.Peer + " settledGripCaptures=" + Worst.Settled
            + " maxCarryW=" + Worst.Carry.Say() + " minSupportW=" + Worst.SupportSettle.Say()
            + " minRawLeftVsBind=" + Worst.RawBind.SayDeg() + " maxPalmVsGrip=" + Worst.Palm.SayDeg()
            + " maxSupportError=" + Worst.Support.Say() + " maxDominantError=" + Worst.Dominant.Say()
            + " maxFlex=" + Worst.Flex.SayDeg() + " maxDeviation=" + Worst.Deviation.SayDeg()
            + " maxTwist=" + Worst.Twist.SayDeg() + " maxDominantPlaneTurn=" + Worst.DominantPlane.SayDeg()
            + " maxSupportPlaneTurn=" + Worst.SupportPlane.SayDeg() + " minLeftProximalCurl=" + Worst.Curl.SayDeg()
            + " maxSolverStep=" + Worst.Step.Say());
        Expect(Worst.Settled > 0, "(c) " + peer + ": at least one settled Weapon-owned capture must be measurable; there were none");
        Expect(Worst.Carry.Value <= .001f, "(a) " + peer
            + ": the Carry layer weight must be 0 in every settled Weapon-owned state; the worst was " + Worst.Carry.Say());
        Expect(Worst.SupportSettle.Value >= .999f, "(a) " + peer
            + ": the support weight must hold at 1 in every settled Weapon-owned state; the worst was " + Worst.SupportSettle.Say());
        Expect(Worst.RawBind.Value >= OpenHandCurl, "(a) " + peer
            + ": the raw left wrist must carry the clip's own articulation rather than the avatar default in every Weapon-owned state; the least was "
            + Worst.RawBind.SayDeg() + " against the " + F(OpenHandCurl) + " deg floor");
        Expect(!float.IsNaN(Worst.Palm.Value) && Worst.Palm.Value <= PalmNormalLimit, "(c) " + peer
            + ": the solved support palm normal must sit within " + F(PalmNormalLimit)
            + " deg of the measured grip normal in every Weapon-owned state; the worst was " + Worst.Palm.SayDeg());
        Expect(Worst.Support.Value <= SupportGapLimit, "(c) " + peer + ": SupportError must stay under " + F(SupportGapLimit)
            + " m in every Weapon-owned state; the worst was " + Worst.Support.Say() + " m");
        Expect(Worst.Dominant.Value <= DominantGapLimit, "(R6) " + peer + ": the dominant seating must stay exact under "
            + F4(DominantGapLimit) + " m; the worst was " + Worst.Dominant.Say() + " m");
        Expect(Worst.Flex.Value <= FlexLimit, "(d) " + peer + ": solved left wrist flexion must stay inside +/-" + F(FlexLimit)
            + " deg; the worst was " + Worst.Flex.SayDeg());
        Expect(Worst.Deviation.Value <= DeviationLimit, "(d) " + peer + ": solved left wrist deviation must stay inside +/-"
            + F(DeviationLimit) + " deg; the worst was " + Worst.Deviation.SayDeg());
        Expect(Worst.Twist.Value <= TwistLimit, "(d) " + peer + ": solved left wrist twist must stay inside +/-" + F(TwistLimit)
            + " deg; the worst was " + Worst.Twist.SayDeg());
        Expect(Worst.DominantPlane.Value <= BendPlaneLimit, "(f) " + peer
            + ": the dominant elbow bend plane must stay within " + F(BendPlaneLimit)
            + " deg of the raw clip at every pitch; the worst was " + Worst.DominantPlane.SayDeg());
        Expect(Worst.SupportPlane.Value <= BendPlaneLimit + 45f, "(R4) " + peer
            + ": the support elbow bend plane must stay within " + F(BendPlaneLimit + 45f)
            + " deg of the raw clip; the worst was " + Worst.SupportPlane.SayDeg());
        Expect(Worst.Curl.Value >= OpenHandCurl, "(R5) " + peer
            + ": no Weapon-owned state may render an open support hand; the smallest left index/middle proximal curl was "
            + Worst.Curl.SayDeg() + " against the " + F(OpenHandCurl) + " deg open-hand floor");
        Expect(Worst.Step.Value <= SupportStepLimit, "(e) " + peer
            + ": no ownership transition may move the solve's support-hand displacement by more than " + F(SupportStepLimit)
            + " m in one frame; the worst was " + Worst.Step.Say() + " m");
    }

    // Every settled capture of a Weapon-owned state has to satisfy the grip contract: the palm
    // pointing where the authored grip frame says, the palm point on SupportPalm, the dominant
    // seating exact, and the wrist inside the anatomical bounds. Each capture only records its
    // worst reading; EmitGripAssertions states the contract once per peer.
    private static void GripSample(Actor actor, Sweep run, string label, float supportWeight)
    {
        run.MinLeftProximalCurl = Mathf.Min(run.MinLeftProximalCurl, LeftMetrics.MinProximalCurl);
        run.MinRightProximalCurl = Mathf.Min(run.MinRightProximalCurl, RightMetrics.MinProximalCurl);
        if (supportWeight < .999f)
        {
            Debug.Log(Tag + "GRIPSKIP '" + label + "' on " + actor.Peer + ": support weight "
                + F4(supportWeight) + " is still blending");
            return;
        }
        Worst.Settled++;
        Worst.RawBind.Take(LeftMetrics.RawVsBind, label, false);
        Worst.Palm.Take(LeftMetrics.PalmVsGrip, label, true);
        Worst.Support.Take(SupportError(actor), label, true);
        Worst.Dominant.Take(DominantError(actor), label, true);
        Worst.Flex.Take(Mathf.Abs(LeftMetrics.SolFlex), label, true);
        Worst.Deviation.Take(Mathf.Abs(LeftMetrics.SolDev), label, true);
        Worst.Twist.Take(Mathf.Abs(LeftMetrics.SolTwist), label, true);
        Worst.DominantPlane.Take(RightMetrics.PlaneTurn, label, true);
        Worst.SupportPlane.Take(LeftMetrics.PlaneTurn, label, true);
    }

    private static bool Crossed(Actor actor, float mark, int frame)
    {
        float nt = Mathf.Repeat(actor.Animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f);
        return frame == 0 ? mark <= 0.001f || nt >= mark : nt >= mark;
    }

    // The solver's own view of the wrist it just wrote, when it has one. Logged beside the
    // fixture's independent measurement so the two derivations can be compared line by line.
    private static string RuntimeResiduals(Actor actor)
    {
        object rifle = Rifle(actor);
        if (rifle == null) return string.Empty;
        var text = new StringBuilder();
        foreach (string name in new[] { "SupportFlexDegrees", "SupportDeviationDegrees", "SupportTwistDegrees",
            "SupportWrapDegrees", "SupportSwivelDegrees", "SupportAbsorbedDegrees" })
        {
            var property = AccessTools.Property(_rifleType, name);
            if (property == null) continue;
            text.Append(" rt").Append(name.Substring(7).Replace("Degrees", string.Empty)).Append("=")
                .Append(F((float)property.GetValue(rifle)));
        }
        return text.ToString();
    }

    private static object Rifle(Actor actor) => _rifleField.GetValue(actor.Aim);
    private static float SupportWeight(Actor actor)
    { object r = Rifle(actor); return r == null ? -1f : (float)_supportWeightField.GetValue(r); }
    private static float SupportError(Actor actor)
    { object r = Rifle(actor); return r == null ? -1f : (float)AccessTools.Property(_rifleType, "SupportError").GetValue(r); }
    private static float DominantError(Actor actor)
    { object r = Rifle(actor); return r == null ? -1f : (float)AccessTools.Property(_rifleType, "DominantError").GetValue(r); }

    private static float AimWeight(Actor actor)
    {
        int layer = (int)Prop(actor.Aim, "AimLayerIndex");
        return layer >= 0 && layer < actor.Animator.layerCount ? actor.Animator.GetLayerWeight(layer) : -1f;
    }

    private static float CarryWeight(Actor actor)
    {
        for (int i = 0; i < actor.Animator.layerCount; i++)
            if (actor.Animator.GetLayerName(i).IndexOf("carry", StringComparison.OrdinalIgnoreCase) >= 0)
                return actor.Animator.GetLayerWeight(i);
        return -1f;
    }

    // ---------------------------------------------------------------- the rifle pass
    private static void RunRifle(GameObject prefab, GameObject template, bool authority)
    {
        var actor = Build(prefab, 0, authority);
        Check(actor.Human, "the rifle avatar is Humanoid; it is "
            + (actor.Animator.avatar == null ? "absent" : actor.Animator.avatar.name));
        actor.Animator.Rebind();
        _boneOwner = actor.Animator;
        BuildRestoreOrder(actor);
        actor.Left = BuildSide(actor, true);
        actor.Right = BuildSide(actor, false);
        _attach.Invoke(actor.Soldier, null);
        object visual = Get(actor.Soldier, "_weaponVisual");
        Check(visual != null, "the production weapon visual exists after TryAttachHostedWeapon");
        actor.Model = AttachWeapon(actor.WeaponRoot, template);
        Set(visual, "_model", actor.Model.gameObject);
        Set(visual, "_attachAttempted", true);
        Debug.Log(Tag + "MODELFRAME peer=" + actor.Peer + " source=" + modelSource
            + " supportPalmLocal=" + V(_supportPalm) + " dominantPalmLocal=" + V(_dominantPalm)
            + " weaponRootLocalOfModel=" + V(actor.Model.localPosition));
        // The model's own geometry in its own local frame, so S3.2 can place a grip against the
        // barrel rather than against a guess: every renderer's bounds and the combined extent.
        var meshBounds = new Bounds(Vector3.zero, Vector3.zero);
        bool firstBound = true;
        foreach (var renderer in actor.Model.GetComponentsInChildren<Renderer>(true))
        {
            // The mesh's own local box carried through the renderer transform into model space, so
            // this is the real extent rather than the inflated world-axis-aligned box.
            var filter = renderer.GetComponent<MeshFilter>();
            var skinned = renderer as SkinnedMeshRenderer;
            Bounds source = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds
                : skinned != null ? skinned.localBounds : renderer.bounds;
            var local = new Bounds(actor.Model.InverseTransformPoint(renderer.transform.TransformPoint(source.center)), Vector3.zero);
            foreach (var corner in new[] { new Vector3(1, 1, 1), new Vector3(1, 1, -1), new Vector3(1, -1, 1), new Vector3(1, -1, -1),
                new Vector3(-1, 1, 1), new Vector3(-1, 1, -1), new Vector3(-1, -1, 1), new Vector3(-1, -1, -1) })
                local.Encapsulate(actor.Model.InverseTransformPoint(
                    renderer.transform.TransformPoint(source.center + Vector3.Scale(source.extents, corner))));
            Debug.Log(Tag + "MODELMESH peer=" + actor.Peer + " renderer=" + renderer.transform.name
                + " localCentre=" + V(local.center) + " localSize=" + V(local.size)
                + " supportPalmOffsetFromCentre=" + V(_supportPalm - local.center)
                + " dominantPalmOffsetFromCentre=" + V(_dominantPalm - local.center));
            if (firstBound) { meshBounds = local; firstBound = false; } else meshBounds.Encapsulate(local);
        }
        if (!firstBound)
            Debug.Log(Tag + "MODELMESH peer=" + actor.Peer + " combinedLocalCentre=" + V(meshBounds.center)
                + " combinedLocalSize=" + V(meshBounds.size) + " min=" + V(meshBounds.min) + " max=" + V(meshBounds.max));
        MeasureGripFrame(actor);
        _lastSupportSampled = false; _skipNextStep = false; Worst = new WorstCase();

        DescribeController(actor);

        var contact = new GameObject("ProbeContact_" + actor.Peer).AddComponent<FixtureCrawler>();
        Objects.Add(contact.gameObject);
        object controller = Get(actor.Soldier, "_combatController");
        Vector3 origin = actor.Root.transform.position;
        Vector3 level = origin + Vector3.forward * 20f + Vector3.up * 1.7f;
        Vector3 up25 = origin + Vector3.forward * 20f + Vector3.up * (1.7f + 20f * Mathf.Tan(25f * Mathf.Deg2Rad));
        Vector3 down20 = origin + Vector3.forward * 20f + Vector3.up * (1.7f - 20f * Mathf.Tan(20f * Mathf.Deg2Rad));
        var looping = new[] { 0f, .25f, .5f, .75f };

        // 1-2: the prime suspect. Patrol with no aim, then patrol with the overlay blended in.
        Aim(actor, controller, contact, false, Vector3.zero);
        Play(actor, "StandingPatrol");
        Step(new Sweep { Actor = actor, Label = "StandingPatrol not aiming", Aiming = false, Marks = looping, Frames = Frames(actor), Grip = true });
        // #1262 P6: a stale contracts bundle (991d75d4) shipped a controller without the #874 Q7 rest
        // states and the DLL only warned. The production binder runs once on the bound rifle controller
        // (the probe drives DriveAimPose directly, which never binds), and every name is also checked on
        // the animator itself so a binder bug cannot hide a missing state.
        if (authority)
        {
            AccessTools.Method(_soldierType, "BindRestStanceStates").Invoke(actor.Soldier, null);
            bool restAuthored = (bool)Get(actor.Soldier, "_restStanceAuthored");
            var restNames = (string[])AccessTools.Field(_soldierType.Assembly.GetType(
                "Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteStancePolicy", true), "RestStanceStateNames").GetValue(null);
            string[] restMissing = restNames.Where(n => !actor.Animator.HasState(0, Animator.StringToHash(n))).ToArray();
            Debug.Log(Tag + "restStates=" + (restAuthored ? "present" : "absent") + " controller="
                + actor.Animator.runtimeAnimatorController.name + " states=" + string.Join(",", restNames));
            Expect(restAuthored && restMissing.Length == 0,
                "#1262 P6: the bound rifle controller carries every rest-stance state (restStates="
                + (restAuthored ? "present" : "absent") + "), missing="
                + (restMissing.Length == 0 ? "none" : string.Join(",", restMissing)));
        }
        Aim(actor, controller, contact, true, level);
        Play(actor, "StandingPatrol");
        var overlay = new Sweep { Actor = actor, Label = "StandingPatrol aiming", Aiming = true, Marks = looping, Frames = Frames(actor), Grip = true };
        Step(overlay);
        Debug.Log(Tag + "OVERLAY peer=" + actor.Peer + " finalAimLayerWeight=" + F(AimWeight(actor))
            + " poseLayerWeight=" + F((float)Prop(actor.Aim, "LayerWeight")));

        // 3-5: the aimed state at three torso pitches, level and inside the 30 up / 22 down clamps.
        foreach (var pair in new[]
        {
            new object[]{"StandingAimed level 20m", level},
            new object[]{"StandingAimed 25 up", up25},
            new object[]{"StandingAimed 20 down", down20}
        })
        {
            Aim(actor, controller, contact, true, (Vector3)pair[1]);
            Play(actor, "StandingAimed");
            Step(new Sweep { Actor = actor, Label = (string)pair[0], Aiming = true, Marks = looping, Frames = Frames(actor), Grip = true });
            Debug.Log(Tag + "PITCH peer=" + actor.Peer + " label=" + (string)pair[0]
                + " pitch=" + F((float)Prop(actor.Aim, "PitchDegrees")) + " layerWeight=" + F((float)Prop(actor.Aim, "LayerWeight")));
        }

        // 5b: a fixture-side ownership experiment, not production behaviour. Every raw wrist above
        // sits exactly on the avatar's default, which only happens if something above the base
        // layer owns the hand. The Carry layer's weight is dropped to zero for two states and the
        // same captures are repeated, so the difference names the owner; the weight is put back
        // afterwards and production is not changed.
        Debug.Log(Tag + "OWNERSHIP peer=" + actor.Peer + " dropping the Carry layer weight to 0 for two states (fixture experiment)");
        int carryLayer = actor.Animator.GetLayerIndex("Carry");
        float carryWeight = actor.Animator.GetLayerWeight(carryLayer);
        actor.Animator.SetLayerWeight(carryLayer, 0f);
        Aim(actor, controller, contact, false, Vector3.zero);
        Play(actor, "StandingPatrol");
        Step(new Sweep { Actor = actor, Label = "CarryLayer0 StandingPatrol", Aiming = false, Marks = looping, Frames = Frames(actor), Extra = "fixtureCarryWeight=0" });
        Aim(actor, controller, contact, true, level);
        Play(actor, "StandingAimed");
        Step(new Sweep { Actor = actor, Label = "CarryLayer0 StandingAimed", Aiming = true, Marks = looping, Frames = Frames(actor), Extra = "fixtureCarryWeight=0" });
        actor.Animator.SetLayerWeight(carryLayer, carryWeight);
        Debug.Log(Tag + "OWNERSHIP peer=" + actor.Peer + " Carry layer weight restored to " + F(carryWeight));

        // The dominant-hand correction is rebuilt from the clip pose every frame, so it must not
        // accumulate. Sixty frames at one fixed aim point measure that directly.
        Aim(actor, controller, contact, true, level);
        Play(actor, "StandingAimed");
        var drift = new Sweep { Actor = actor, Label = "StandingAimed 60-frame drift", Aiming = true, Frames = 60, Marks = new[] { .5f } };
        Step(drift);
        Debug.Log(Tag + "DRIFT peer=" + actor.Peer + " maxRightHandFrameDeltaAfterFrame10=" + F(drift.MaxRightDelta)
            + " lastFrameDelta=" + F(drift.LastRightDelta));

        // 6-8: crouch, aimed and not, plus the crouched fire pose when the controller has one.
        actor.Animator.SetBool("Crouched", true);
        string crouch = Resolve(actor, "CrouchedLocomotion", false);
        foreach (var pair in new[]
        {
            new object[]{"Crouched not aiming", false, Vector3.zero},
            new object[]{"Crouched aiming", true, level}
        })
        {
            Aim(actor, controller, contact, (bool)pair[1], (Vector3)pair[2]);
            if (crouch != null) Play(actor, crouch);
            Step(new Sweep { Actor = actor, Label = (string)pair[0], Aiming = (bool)pair[1], Marks = looping, Frames = Frames(actor), Grip = true });
        }
        string crouchFire = Resolve(actor, "CrouchFire", false);
        if (crouchFire != null)
        {
            Aim(actor, controller, contact, true, level);
            Play(actor, crouchFire);
            Step(new Sweep { Actor = actor, Label = "CrouchFire", Aiming = true, Marks = new[] { .25f, .5f, .75f }, Frames = Frames(actor), Grip = true });
        }
        actor.Animator.SetBool("Crouched", false);

        // 9: the signal gesture, driven through the production networked trigger.
        Aim(actor, controller, contact, false, Vector3.zero);
        // AllowsGesture refuses a signal while the controller still holds a contact, so the live
        // contact is dropped first and the production networked trigger is then the driver.
        // #1293 R1: the remembered half is a squad-table row, and this probe has no squad table.
        Set(controller, "_playerTarget", null);
        Play(actor, "StandingPatrol");
        int patrolHash = Animator.StringToHash("StandingPatrol");
        try { _trigger.Invoke(actor.Soldier, new object[] { "Signal" }); }
        catch (Exception e) { Debug.Log(Tag + "UNRESOLVED TriggerAnimationNetworked: " + (e.InnerException ?? e).Message); }
        for (int frame = 0; frame < 10; frame++) actor.Animator.Update(Dt);
        if (actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash == patrolHash && !actor.Animator.IsInTransition(0))
        {
            string signal = Resolve(actor, "Signal", false);
            Debug.Log(Tag + "UNRESOLVED the Signal trigger did not leave StandingPatrol; playing the state directly");
            if (signal != null) Play(actor, signal);
        }
        Step(new Sweep { Actor = actor, Label = "Signal", Aiming = false, Marks = new[] { .25f, .5f, .75f }, Frames = 90, Grip = true });

        // 10: walk and run locomotion, aimed and not, then the dedicated aimed-locomotion states.
        foreach (var pair in new[]
        {
            new object[]{"Walk not aiming", 1.6f, false},
            new object[]{"Walk aiming", 1.6f, true},
            new object[]{"Run not aiming", 3.6f, false},
            new object[]{"Run aiming", 3.6f, true}
        })
        {
            actor.Animator.SetFloat("Speed", (float)pair[1]);
            actor.Animator.SetFloat("MoveSpeed", (float)pair[1]);
            actor.Animator.SetFloat("MoveZ", (float)pair[1] / 3.6f);
            Aim(actor, controller, contact, (bool)pair[2], (bool)pair[2] ? level : Vector3.zero);
            Play(actor, "StandingPatrol");
            Step(new Sweep { Actor = actor, Label = (string)pair[0], Aiming = (bool)pair[2], Marks = looping, Frames = Frames(actor), Grip = true });
        }
        foreach (string fire in new[] { "WalkingFire", "RunningFire" })
        {
            string resolved = Resolve(actor, fire, false);
            if (resolved == null) continue;
            Aim(actor, controller, contact, true, level);
            Play(actor, resolved);
            Step(new Sweep { Actor = actor, Label = fire, Aiming = true, Marks = looping, Frames = Frames(actor), Grip = true });
        }
        actor.Animator.SetFloat("Speed", 0f); actor.Animator.SetFloat("MoveSpeed", 0f); actor.Animator.SetFloat("MoveZ", 0f);

        // 11: reload, the one release the design runs with the solver still evaluating.
        var weapon = Get(actor.Soldier, "_weaponState");
        object snapshot = Prop(weapon, "Value");
        object reloading = Activator.CreateInstance(snapshot.GetType());
        FieldInfo stateField = AccessTools.Field(snapshot.GetType(), "State");
        stateField.SetValue(reloading, Enum.Parse(stateField.FieldType, "Reloading"));
        AccessTools.Field(snapshot.GetType(), "Magazine").SetValue(reloading, (byte)0);
        Aim(actor, controller, contact, true, level);
        Play(actor, "StandingAimed");
        Step(new Sweep { Actor = actor, Label = "Reload preroll", Aiming = true, Marks = new[] { .5f }, ByTime = true, Frames = 20, Grip = true });
        Set(weapon, "m_InternalValue", reloading);
        // The controller has no state literally named Reload; the production Reload trigger is the
        // driver and whichever state it lands in is recorded on every capture line.
        actor.Animator.SetTrigger("Reload");
        var reloadRun = new Sweep { Actor = actor, Label = "Reload", Aiming = true, Marks = new[] { 0f, .1f, .17f, .25f, .5f, 1f }, ByTime = true, Frames = 60, Transition = true };
        Step(reloadRun);
        Debug.Log(Tag + "RELEASE peer=" + actor.Peer + " label=Reload maxSupportWeight=" + F(reloadRun.MaxSupportWeight)
            + " minSupportWeight=" + F(reloadRun.MinSupportWeight) + " zeroAtFrame=" + reloadRun.ReleaseFrame
            + " zeroAtSeconds=" + F(reloadRun.ReleaseFrame < 0 ? -1f : reloadRun.ReleaseFrame * Dt));
        Set(weapon, "m_InternalValue", snapshot);
        Play(actor, "StandingAimed");
        var reacquire = new Sweep { Actor = actor, Label = "Reload return to Weapon", Aiming = true, Marks = new[] { 0f, .033f, .1f, .17f, 1f }, ByTime = true, Frames = 45, Grip = true, Transition = true };
        Step(reacquire);
        Debug.Log(Tag + "REACQUIRE peer=" + actor.Peer + " label=Reload minSupportWeight=" + F(reacquire.MinSupportWeight)
            + " maxSupportWeight=" + F(reacquire.MaxSupportWeight));

        // 12: cargo carry through the production hand-ownership predicate, then its release window,
        // then the return to Weapon. Time.time cannot advance headless, so the release window is
        // moved by writing _carryReleaseUntil; the extra= field on each line says which it is.
        // #874 S3.2 (b): the same aimed state is captured immediately before and immediately after
        // the whole cycle, from the same Animator.Play at the same normalized time, so the raw
        // (pre-solver) dominant arm has to come back to exactly the numbers it left.
        Aim(actor, controller, contact, true, level);
        Play(actor, "StandingAimed");
        Step(new Sweep { Actor = actor, Label = "PreCarry StandingAimed", Aiming = true, Marks = new[] { 1f }, ByTime = true, Frames = 30, Grip = true });
        float preCarryRightVsBind = RightMetrics.RawVsBind, preCarryLeftVsBind = LeftMetrics.RawVsBind;
        Vector3 preCarryRightHand = RightMetrics.RawHandPos;
        Debug.Log(Tag + "PRECARRY peer=" + actor.Peer + " rawRightVsBind=" + F(preCarryRightVsBind)
            + " rawRightHandPos=" + V(preCarryRightHand) + " rawLeftVsBind=" + F(preCarryLeftVsBind));
        carrier = true;
        Aim(actor, controller, contact, false, Vector3.zero);
        Play(actor, "StandingPatrol");
        var cargo = new Sweep { Actor = actor, Label = "Carry Cargo", Aiming = false, Marks = new[] { .25f, 1f }, ByTime = true, Frames = 40, Transition = true, Extra = "occupiedCargoHands=true(prefixed)" };
        Step(cargo);
        Debug.Log(Tag + "CARRY peer=" + actor.Peer + " phase=Cargo minSupportWeight=" + F(cargo.MinSupportWeight)
            + " maxSupportWeight=" + F(cargo.MaxSupportWeight) + " zeroAtFrame=" + cargo.ReleaseFrame);
        carrier = false;
        Set(actor.Soldier, "_carryReleaseUntil", Time.time + 5f);
        var releasing = new Sweep { Actor = actor, Label = "Carry Releasing", Aiming = false, Marks = new[] { .1f, .5f }, ByTime = true, Frames = 20, Transition = true, Extra = "carryReleaseUntil=written(Time.time+5)" };
        Step(releasing);
        Set(actor.Soldier, "_carryReleaseUntil", Time.time - 1f);
        var backToWeapon = new Sweep { Actor = actor, Label = "Carry back to Weapon", Aiming = false, Marks = new[] { 0f, .033f, .25f, 1f }, ByTime = true, Frames = 40, Grip = true, Transition = true, Extra = "carryReleaseUntil=expired(written)" };
        Step(backToWeapon);
        Debug.Log(Tag + "CARRY peer=" + actor.Peer + " phase=BackToWeapon minSupportWeight=" + F(backToWeapon.MinSupportWeight)
            + " maxSupportWeight=" + F(backToWeapon.MaxSupportWeight));
        Aim(actor, controller, contact, true, level);
        Play(actor, "StandingAimed");
        Step(new Sweep { Actor = actor, Label = "PostCarry StandingAimed", Aiming = true, Marks = new[] { 1f }, ByTime = true, Frames = 30, Grip = true });
        float rightDrift = Mathf.Abs(RightMetrics.RawVsBind - preCarryRightVsBind);
        float rightHandDrift = Vector3.Distance(RightMetrics.RawHandPos, preCarryRightHand);
        Debug.Log(Tag + "POSTCARRY peer=" + actor.Peer + " rawRightVsBind=" + F(RightMetrics.RawVsBind)
            + " rawRightHandPos=" + V(RightMetrics.RawHandPos) + " rawLeftVsBind=" + F(LeftMetrics.RawVsBind)
            + " rightWristDrift=" + F(rightDrift) + " rightHandDrift=" + F4(rightHandDrift));
        Expect(rightDrift <= 1f, "(b) " + actor.Peer
            + ": one cargo cycle must leave the raw dominant wrist where it found it; StandingAimed read "
            + F(preCarryRightVsBind) + " deg from bind before and " + F(RightMetrics.RawVsBind)
            + " deg after, a drift of " + F(rightDrift) + " deg against the 1 deg tolerance");
        Expect(rightHandDrift <= .01f, "(b) " + actor.Peer
            + ": one cargo cycle must leave the raw dominant hand where it found it; it moved "
            + F4(rightHandDrift) + " m against the 0.01 m tolerance");
        Expect(Mathf.Abs(LeftMetrics.RawVsBind - preCarryLeftVsBind) <= 1f, "(b) " + actor.Peer
            + ": one cargo cycle must leave the raw support wrist where it found it; it moved "
            + F(Mathf.Abs(LeftMetrics.RawVsBind - preCarryLeftVsBind)) + " deg against the 1 deg tolerance");

        // 13: climbing, which is Traversal ownership, then the return to a patrol pose.
        Set(actor.Soldier, "_climbingPose", true);
        actor.Animator.SetBool("Climbing", true);
        Step(new Sweep { Actor = actor, Label = "Climbing mount", Aiming = false, Marks = new[] { 0f, .25f, .5f }, ByTime = true, Frames = 30, Transition = true });
        Step(new Sweep { Actor = actor, Label = "Climbing hold", Aiming = false, Marks = new[] { .5f, 1f }, ByTime = true, Frames = 40 });
        Set(actor.Soldier, "_climbingPose", false);
        actor.Animator.SetBool("Climbing", false);
        // No Play here: S3.1 measured that the Climbing bool has no layer-0 transition on this
        // controller, so the state never left StandingPatrol and a restart would only have hidden
        // the ownership frame from the per-frame support-travel bound.
        var afterClimb = new Sweep { Actor = actor, Label = "Climb back to Weapon", Aiming = false, Marks = new[] { 0f, .033f, .25f, 1f }, ByTime = true, Frames = 40, Grip = true, Transition = true };
        Step(afterClimb);
        Debug.Log(Tag + "CLIMB peer=" + actor.Peer + " backToWeapon minSupportWeight=" + F(afterClimb.MinSupportWeight)
            + " maxSupportWeight=" + F(afterClimb.MaxSupportWeight));

        // 14: hit and death mid-clip, driven by the production trigger and the Dead bool rather than
        // by a state name, because the controller names neither state after its parameter.
        Play(actor, "StandingPatrol");
        actor.Animator.SetTrigger("Hit");
        Step(new Sweep { Actor = actor, Label = "Hit", Aiming = false, Marks = new[] { .1f, .25f, .5f }, ByTime = true, Frames = 45, Transition = true });
        actor.Animator.SetBool("Dead", true);
        Step(new Sweep { Actor = actor, Label = "Death clip", Aiming = false, Marks = new[] { .25f, .5f, 1f }, ByTime = true, Frames = 60, Transition = true });
        // The same clip once the lifecycle also knows the actor is dead: the solver must be inert.
        actor.Soldier.isEnemyDead = true;
        var deadLifecycle = new Sweep { Actor = actor, Label = "Death lifecycle", Aiming = false, Marks = new[] { .3f }, ByTime = true, Frames = 12, Transition = true };
        Step(deadLifecycle);
        float deadMoved = 0f;
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
            if (deadLifecycle.LastRaw.Mapped[i])
                deadMoved = Mathf.Max(deadMoved, Vector3.Distance(deadLifecycle.LastRaw.Pos[i], deadLifecycle.LastSolved.Pos[i]));
        Debug.Log(Tag + "DEAD peer=" + actor.Peer + " owner=" + _handOwner.GetValue(actor.Soldier)
            + " maxBoneMovedBySolver=" + F4(deadMoved) + " supportWeight=" + F(SupportWeight(actor)));
        actor.Soldier.isEnemyDead = false;
        actor.Animator.SetBool("Dead", false);

        // 15: boarded. The lifecycle takes the weapon away, so nothing may be written at all.
        Play(actor, "StandingPatrol");
        var flags = Get(actor.Soldier, "_poseFlags");
        byte held = (byte)Prop(flags, "Value");
        Set(flags, "m_InternalValue", (byte)(held | BoardedPoseFlag));
        Set(actor.Soldier, "_boardedShip", true);
        var boarded = new Sweep { Actor = actor, Label = "Boarded", Aiming = true, Marks = new[] { .5f }, ByTime = true, Frames = 20, Transition = true };
        Step(boarded);
        float moved = 0f;
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
            if (boarded.LastRaw.Mapped[i])
                moved = Mathf.Max(moved, Vector3.Distance(boarded.LastRaw.Pos[i], boarded.LastSolved.Pos[i]));
        Debug.Log(Tag + "BOARDED peer=" + actor.Peer + " owner=" + _handOwner.GetValue(actor.Soldier)
            + " maxBoneMovedBySolver=" + F4(moved) + " supportWeight=" + F(SupportWeight(actor)));
        Check(moved < 1e-4f, actor.Peer
            + " boarded: the solver must not write any bone while the lifecycle holds no weapon; it moved " + F4(moved) + " m");
        Set(flags, "m_InternalValue", held);
        Set(actor.Soldier, "_boardedShip", false);

        // #1271 S6 (a): the rest hold on the clip's own palms, then the support grip through a crossing. Run
        // last because each sweep advances the Aim layer's own idle loop, which Animator.Play on layer 0 never
        // resets, and row (b) compares two captures that must stand at the phases they always stood at.
        RunRestHold(actor, controller, contact);
        RunCrossingGrip(actor, controller, contact);
        actor.Animator.SetFloat("Speed", 0f); actor.Animator.SetFloat("MoveSpeed", 0f); actor.Animator.SetFloat("MoveZ", 0f);

        // #1283 S3b: the two stance returns to the rest carry, each played over its whole state as the
        // runtime's Aiming / HandsUnavailable change enters it, so their settled WRIST readings and the
        // per-frame support travel feed EmitGripAssertions. Measurements: the bundle authors these states.
        var marks = new[] { 0f, .25f, .5f, .75f, .95f };
        Aim(actor, controller, contact, true, level);
        Play(actor, "StandingAimed");
        Step(new Sweep { Actor = actor, Label = "AimToRest preroll", Aiming = true, Marks = new[] { 1f }, ByTime = true, Frames = 30 });
        Aim(actor, controller, contact, false, Vector3.zero);
        Play(actor, "AimToRest");
        Step(new Sweep { Actor = actor, Label = "Transition AimToRest", Aiming = false, Marks = marks, Frames = Frames(actor), Grip = true, Transition = true });
        actor.Animator.SetBool("HandsUnavailable", true);
        Play(actor, "RestToSlung");
        Step(new Sweep { Actor = actor, Label = "SlungToRest preroll", Aiming = false, Marks = new[] { 1f }, ByTime = true, Frames = Frames(actor) });
        actor.Animator.SetBool("HandsUnavailable", false);
        Play(actor, "SlungToRest");
        // #1283 S3b: the runtime pins the support hand (owner Weapon, weight 1) for the whole draw, so only the settled end is a grip state.
        Step(new Sweep { Actor = actor, Label = "Transition SlungToRest", Aiming = false, Marks = marks, Frames = Frames(actor), Transition = true });
        Play(actor, "SlungToRest");
        Step(new Sweep { Actor = actor, Label = "Transition SlungToRest settled", Aiming = false, Marks = new[] { .95f }, Frames = Frames(actor), Grip = true });

        // The two contract assertions a probe may make about the solver itself.
        Aim(actor, controller, contact, true, level);
        Play(actor, "StandingAimed");
        var settle = new Sweep { Actor = actor, Label = "StandingAimed settle", Aiming = true, Marks = new[] { 1f }, ByTime = true, Frames = 30, Grip = true };
        Step(settle);
        Check(settle.MaxSupportWeight >= .999f, actor.Peer
            + ": the support weight must reach 1 in a Weapon-owned aimed state, it peaked at " + F(settle.MaxSupportWeight));
        float error = SupportError(actor);
        Check(!float.IsNaN(error) && !float.IsInfinity(error) && error >= 0f, actor.Peer + ": SupportError must be finite, was " + error);
        EmitGripAssertions(actor);
        Debug.Log(Tag + "SUMMARY peer=" + actor.Peer + " capturesSoFar=" + captures + " supportErrorAtSettle=" + F4(error));
        RunRestSource(actor);
    }

    // #1283 S3b A1: the Rifle Down rest clips were imported against the posed default frame of
    // 'Rifle Idle 2.fbx' (BlacksiteRifleDownAvatar), so on the soldier RestRunForward lifts the hands
    // above the head about 1.8 m apart. Each bundled clip is played alone on the soldier's own Animator
    // (a PlayableGraph, foot IK off, no controller, no rifle solver: the raw skeleton) at phases k/8 of
    // one cycle and compared with the source FBX on its own rig. The reference rows are the SOURCE
    // per-phase values of the S3b E2 probe (artifacts pass6/s3b/probe/S3bRestProbeE2.cs,
    // e2-probe-lines.txt, 2026-09-30) for 'Rifle down Walk forward.fbx', 'rest run forward.fbx' and
    // 'rifle down walk backwards.fbx' (Animations/Insurgent/Rifle Down), with E2's metrics: lNormHH and
    // rNormHH = (hand.y - head.y) / |head - hips| in root-local space, spanNormArm = |lHand - rHand| /
    // the left upper arm -> lower arm -> hand length. The broken import misses them by 1.45-1.74.
    private const float RestSourceLimit = .05f;
    private static readonly string[] RestSourceMetrics = { "lNormHH", "rNormHH", "spanNormArm" };
    private static readonly (string Clip, float[,] Reference)[] RestSource =
    {
        ("RestWalkForward", new float[,]
        {
            { -.916f, -.745f, .909f }, { -.890f, -.735f, .907f }, { -.901f, -.729f, .914f }, { -.931f, -.722f, .909f },
            { -.931f, -.739f, .910f }, { -.904f, -.740f, .915f }, { -.892f, -.751f, .915f }, { -.912f, -.756f, .913f },
        }),
        ("RestRunForward", new float[,]
        {
            { -.684f, -.683f, .793f }, { -.585f, -.663f, .799f }, { -.582f, -.697f, .795f }, { -.704f, -.702f, .784f },
            { -.720f, -.604f, .790f }, { -.681f, -.492f, .800f }, { -.722f, -.493f, .792f }, { -.756f, -.613f, .792f },
        }),
        ("RestWalkBackward", new float[,]
        {
            { -.916f, -.745f, .909f }, { -.886f, -.746f, .909f }, { -.889f, -.744f, .909f }, { -.932f, -.755f, .909f },
            { -.927f, -.752f, .909f }, { -.923f, -.739f, .909f }, { -.916f, -.735f, .909f }, { -.923f, -.756f, .909f },
        }),
    };

    private static void RunRestSource(Actor actor)
    {
        var animator = actor.Animator;
        var controller = animator.runtimeAnimatorController;
        Transform root = animator.transform;
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips), head = animator.GetBoneTransform(HumanBodyBones.Head);
        Transform lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand), rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform upper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm), lower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Vector3 Local(Transform t) => Quaternion.Inverse(root.rotation) * (t.position - root.position);
        bool rootMotion = animator.applyRootMotion;
        animator.applyRootMotion = false;
        // The clip alone drives the skeleton: the controller is restored and the animator rebound below.
        animator.runtimeAnimatorController = null;
        try
        {
            foreach (var (clipName, reference) in RestSource)
            {
                var clip = controller == null ? null : controller.animationClips.FirstOrDefault(c => c != null && c.name == clipName);
                if (clip == null || hips == null || head == null || lHand == null || rHand == null || upper == null || lower == null)
                {
                    Expect(false, "#1283 S3b A1: the bundled " + clipName + " on the soldier reproduces its source FBX: " + actor.Peer
                        + " has no such clip on its controller or no mapped hips/head/arm bones");
                    continue;
                }
                float worst = -1f;
                string worstMetric = "none";
                int worstK = -1;
                var graph = PlayableGraph.Create("S3b rest source " + clipName);
                try
                {
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var playable = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
                    playable.SetApplyFootIK(false);
                    UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "Pose", animator).SetSourcePlayable(playable);
                    graph.Play();
                    for (int k = 0; k < 8; k++)
                    {
                        playable.SetTime(k / 8f * clip.length);
                        graph.Evaluate(0f);
                        Vector3 l = Local(lHand), r = Local(rHand), h = Local(head);
                        float hipsHead = Vector3.Distance(hips.position, head.position);
                        float arm = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, lHand.position);
                        float[] got = { (l.y - h.y) / hipsHead, (r.y - h.y) / hipsHead, (l - r).magnitude / arm };
                        Debug.Log(Tag + "RESTSOURCE peer=" + actor.Peer + " clip=" + clipName + " k=" + k + " lH=" + F(got[0]) + " rH=" + F(got[1])
                            + " span=" + F(got[2]) + " ref=(" + F(reference[k, 0]) + "," + F(reference[k, 1]) + "," + F(reference[k, 2]) + ")");
                        for (int m = 0; m < got.Length; m++)
                        {
                            float error = Mathf.Abs(got[m] - reference[k, m]);
                            if (float.IsNaN(error)) error = float.PositiveInfinity;
                            if (error <= worst) continue;
                            worst = error; worstMetric = RestSourceMetrics[m]; worstK = k;
                        }
                    }
                }
                finally { graph.Destroy(); }
                Expect(worst >= 0f && worst <= RestSourceLimit, "#1283 S3b A1: the bundled " + clipName + " on the soldier reproduces its source FBX within "
                    + F(RestSourceLimit) + " (hips-to-head and arm normalised): worst " + worstMetric + " " + F(worst) + " at phase k=" + worstK
                    + " (peer " + actor.Peer + ")");
            }
        }
        finally
        {
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = rootMotion;
            animator.Rebind();
            animator.Update(0f);
        }
    }

    // #1271 S6 (a): the two palms the solver starts from, read on entry to BlacksiteRiflePose.Apply -
    // after the torso pitch, before any write - with the solver's own palm definition, so the rest
    // hold is judged against the solver's own targets rather than a raw capture a pitch has moved.
    private static Vector3 _entryLeftPalm, _entryRightPalm;
    private static int _solverEntries;
    private static void SolverEntry()
    {
        Transform left = BoneOf(HumanBodyBones.LeftHand), right = BoneOf(HumanBodyBones.RightHand);
        if (left == null || right == null) return;
        Transform leftFinger = BoneOf(HumanBodyBones.LeftMiddleProximal), rightFinger = BoneOf(HumanBodyBones.RightMiddleProximal);
        _entryLeftPalm = leftFinger == null ? left.position : Vector3.Lerp(left.position, leftFinger.position, .5f);
        _entryRightPalm = rightFinger == null ? right.position : Vector3.Lerp(right.position, rightFinger.position, .5f);
        _solverEntries++;
    }

    // #1271 S6 (a) A1: a rest carry is held in the clip's two hands, not on the dominant wrist alone. In
    // RifleIdle, RestWalkForward and RestRunForward - not aiming, weapon Ready, Weapon ownership - the
    // solved rifle's grip axis (DominantPalm to SupportPalm in the model) must lie on the line between
    // the two palms the solver starts from, on every settled frame. The raw capture is the rifle as the
    // clip's dominant hand holds it, which is exactly what a rotation solved only when aiming leaves at
    // rest, so its angle is printed beside the solved one as the margin over that mutation.
    private const float RestAxisLimit = 5f;
    private static void RunRestHold(Actor actor, object controller, Component contact)
    {
        Vector3 grip = _supportPalm - _dominantPalm;
        Aim(actor, controller, contact, false, Vector3.zero);
        foreach (var row in new[] { new object[] { "RifleIdle", 0f }, new object[] { "RestWalkForward", .55f }, new object[] { "RestRunForward", 1f } })
        {
            string clip = (string)row[0];
            float moveZ = (float)row[1];
            actor.Animator.SetFloat("MoveX", 0f); actor.Animator.SetFloat("MoveZ", moveZ);
            actor.Animator.SetFloat("Speed", moveZ * 3.6f); actor.Animator.SetFloat("MoveSpeed", moveZ * 3.6f);
            Play(actor, "StandingPatrol");
            float worst = -1f, clipHeld = -1f, span = -1f, minWeight = 2f;
            string mix = "none";
            int settled = 0, entries = _solverEntries;
            var hold = new Sweep { Actor = actor, Label = "Rest hold " + clip, Aiming = false, Marks = new[] { .25f, .75f }, Frames = Frames(actor), Grip = true };
            hold.OnFrame = (frame, raw, solved) =>
            {
                bool solvedThisFrame = _solverEntries != entries;
                entries = _solverEntries;
                if (frame < 8 || !solvedThisFrame) return;
                settled++;
                minWeight = Mathf.Min(minWeight, Weight(Current(actor.Animator), clip));
                Vector3 line = _entryLeftPalm - _entryRightPalm;
                float angle = Angle(solved.ModelRot * grip, line);
                if (angle <= worst) return;
                worst = angle; clipHeld = Angle(raw.ModelRot * grip, line); span = line.magnitude; mix = Describe(Current(actor.Animator));
            };
            Step(hold);
            if (clip == "RestWalkForward" && actor.Peer == "host")
                BlacksitePresentationCapture.ShotAround("rest-walk-rifle", actor.Root.transform, 2.5f, 1.2f);
            Expect(settled > 0 && minWeight >= .5f && worst >= 0f && worst <= RestAxisLimit, "#1271 S6 (a) A1 " + actor.Peer
                + " rifle '" + clip + "' (clip weight at least " + F(minWeight) + " at MoveZ " + F(moveZ) + ", base layer " + mix + "): the solved grip axis must lie within "
                + F(RestAxisLimit) + " deg of the line between the solver's own palms on every settled frame; worst " + F(worst) + " deg over "
                + settled + " solved frames, where the clip-held rifle was " + F(clipHeld) + " deg off (what an aim-only rotation leaves), with the palms "
                + F4(span) + " m apart against the rifle's own " + F4(grip.magnitude) + " m grip span");
        }
        Expect(actor.Animator.GetLayerIndex("LowReady") == -1,
            "#1283 S3b: the controller carries no LowReady layer (the retired arm overlay), so no rest gait can blend it in");
    }

    // #1271 S6 (a) A2: the hands through a crossing as production publishes one. A 0.4 s interior jump (the
    // 2026-09-29 playtest's ran 0.19-0.54 s) plays no clip and swaps no controller, so it takes no hands: the
    // host publishes the jumping bit, the Jump kind and a rate ShowsJumpClip refuses, and holds the leg on its
    // navigator (RequiresBothHands, the host's immediate half; a client has no leg). The owner that held the
    // hands keeps them - the rifle stays drawn with the support hand on its grip, and a carrier keeps its cargo.
    // A weapon the host holds Disabled while the hands are the rifle's (an elevator ride, an entrance, the
    // think before it re-arms after a climb) keeps the support hand on the grip as well.
    private const float CrossingGripLimit = .05f;
    private static void RunCrossingGrip(Actor actor, object controller, Component contact)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        const int hopFrames = 12;
        string peer = actor.Peer;
        bool host = peer == "host";
        var presentation = _soldierType.Assembly.GetType(ns + "BlacksiteTraversalPresentation", true);
        float rate = (float)AccessTools.Method(presentation, "JumpAnimatorSpeed").Invoke(null, new object[] { hopFrames * Dt });
        Check(!(bool)AccessTools.Method(presentation, "ShowsJumpClip").Invoke(null, new object[] { rate }),
            "#1271 S6 (a) A2: a " + F(hopFrames * Dt) + " s interior jump (clip rate " + F(rate) + ") plays no jump clip");
        byte jump = Convert.ToByte(Enum.Parse(_soldierType.Assembly.GetType(ns + "BlacksiteTraversalKind", true), "Jump"));
        var legType = _soldierType.Assembly.GetType(ns + "BlacksiteLinkCrossing", true);
        object navigator = Prop(actor.Soldier, "Navigator");
        // Detour's interior jump lasts planar / speed * 0.5: 2 m at 2.5 m/s is the 0.4 s hop, 4 m a 0.8 s clip jump.
        Func<float, object> leg = metres => Activator.CreateInstance(legType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            null, new object[] { Vector3.zero, Vector3.zero, Vector3.forward * metres, 2.5f, 2.5f }, null);
        if (host)
        {
            Set(navigator, "_jump", leg(4f));
            bool clipJump = (bool)Prop(navigator, "RequiresBothHands");
            Set(navigator, "_jump", leg(2f));
            bool hop = (bool)Prop(navigator, "RequiresBothHands");
            Set(navigator, "_jump", null);
            Expect(clipJump && !hop, "#1271 S6 (a) A2 host: the navigator's immediate half takes both hands for a 0.8 s interior jump ("
                + clipJump + ") and not for a 0.4 s hop (" + hop + ")");
        }
        object kind = Get(actor.Soldier, "_traversalKind"), speed = Get(actor.Soldier, "_crossingPlaybackSpeed");
        void Hop(string label, string owner)
        {
            if (host) Set(navigator, "_jump", leg(2f));
            Set(kind, "m_InternalValue", jump);
            Set(speed, "m_InternalValue", rate);
            Set(actor.Soldier, "_jumpingPose", true);
            int other = 0, hidden = 0, carrying = 0;
            float least = 2f, worst = 0f;
            string seen = owner;
            var run = new Sweep { Actor = actor, Label = label, Aiming = false, Marks = new[] { .2f }, ByTime = true, Frames = hopFrames, Transition = true,
                Extra = "jumpingPose=true kind=Jump rate=" + F(rate) + "(written) navigatorLeg=" + (host ? "0.4s" : "none") };
            run.OnFrame = (frame, raw, solved) =>
            {
                string now = _handOwner.GetValue(actor.Soldier).ToString();
                if (now != owner) { other++; seen = now; }
                if (!actor.Model.gameObject.activeSelf) hidden++;
                if ((bool)Prop(actor.Soldier, "CarryClipHeld")) carrying++;
                least = Mathf.Min(least, SupportWeight(actor));
                worst = Mathf.Max(worst, SupportError(actor));
            };
            Step(run);
            Set(actor.Soldier, "_jumpingPose", false);
            Set(kind, "m_InternalValue", (byte)0);
            Set(speed, "m_InternalValue", 1f);
            if (host) Set(navigator, "_jump", null);
            string text = "#1271 S6 (a) A2 " + peer + " " + label + ": through a " + F(hopFrames * Dt) + " s hop that plays no clip the "
                + owner + " owner keeps the hands on every frame (another owner on " + other + " frames" + (other > 0 ? ", " + seen : "") + ")";
            if (owner == "Weapon")
                Expect(other == 0 && hidden == 0 && least >= .999f && worst < CrossingGripLimit, text + ", the rifle stays drawn (hidden on "
                    + hidden + " frames), the support weight holds at 1 (least " + F(least) + ") and SupportError under " + F(CrossingGripLimit)
                    + " m (worst " + F4(worst) + " m)");
            else
                Expect(other == 0 && carrying == hopFrames, text + " and the carry clip holds (" + carrying + " of " + hopFrames + " frames)");
        }

        Aim(actor, controller, contact, false, Vector3.zero);
        actor.Animator.SetFloat("MoveX", 0f); actor.Animator.SetFloat("MoveZ", .55f);
        actor.Animator.SetFloat("Speed", .55f * 3.6f); actor.Animator.SetFloat("MoveSpeed", .55f * 3.6f);
        Play(actor, "StandingPatrol");
        Step(new Sweep { Actor = actor, Label = "Hop preroll", Aiming = false, Marks = new[] { .5f }, ByTime = true, Frames = 20, Grip = true });
        Hop("rifleman", "Weapon");

        var weapon = Get(actor.Soldier, "_weaponState");
        object ready = Prop(weapon, "Value");
        object disabled = Activator.CreateInstance(ready.GetType());
        FieldInfo stateField = AccessTools.Field(ready.GetType(), "State");
        stateField.SetValue(disabled, Enum.Parse(stateField.FieldType, "Disabled"));
        Set(weapon, "m_InternalValue", disabled);
        float held = 2f, gap = 0f;
        var hold = new Sweep { Actor = actor, Label = "Disabled in the hands", Aiming = false, Marks = new[] { .2f }, ByTime = true, Frames = 12, Grip = true,
            Transition = true, Extra = "weapon=Disabled(written)" };
        hold.OnFrame = (frame, raw, solved) => { held = Mathf.Min(held, SupportWeight(actor)); gap = Mathf.Max(gap, SupportError(actor)); };
        Step(hold);
        Set(weapon, "m_InternalValue", ready);
        Expect(held >= .999f && gap < CrossingGripLimit, "#1271 S6 (a) A2 " + peer + " rifle: a weapon held Disabled while the hands are the "
            + "rifle's keeps the support hand on the grip: least support weight " + F(held) + ", worst SupportError " + F4(gap) + " m against "
            + F(CrossingGripLimit));

        carrier = true;
        Step(new Sweep { Actor = actor, Label = "Carrier preroll", Aiming = false, Marks = new[] { .25f }, ByTime = true, Frames = 10, Transition = true,
            Extra = "occupiedCargoHands=true(prefixed)" });
        Hop("carrier", "Cargo");
        carrier = false;
        // The first frame back arms the carry handback; Time.time is frozen headless, so the window is then expired by hand.
        Step(new Sweep { Actor = actor, Label = "Carrier releasing", Aiming = false, Frames = 2, Transition = true });
        Set(actor.Soldier, "_carryReleaseUntil", Time.time - 1f);
        Step(new Sweep { Actor = actor, Label = "Carrier back to Weapon", Aiming = false, Marks = new[] { .5f }, ByTime = true, Frames = 20, Transition = true,
            Extra = "carryReleaseUntil=expired(written)" });
    }

    // Host authority resolves the aim point through the production combat controller; a client peer
    // reads the replicated NetworkVariable. Both production paths are therefore exercised.
    private static void Aim(Actor actor, object controller, Component contact, bool aiming, Vector3 point)
    {
        if (aiming)
        {
            contact.transform.position = point - Vector3.up * 1.1f;
            // #1293 R1: the live contact is the host's aim source; the remembered point is a squad
            // table row, and this probe has no squad table.
            Set(controller, "_enemyTarget", contact);
        }
        else
        {
            Set(controller, "_enemyTarget", null);
        }
        var replicated = Get(actor.Soldier, "_aimPoint");
        Set(replicated, "m_InternalValue", aiming ? point : Vector3.zero);
        actor.Animator.SetBool("Aiming", aiming);
    }

    private static void Play(Actor actor, string state)
    {
        actor.Animator.Play(state, 0, 0f);
        actor.Animator.Update(0f);
        // A fixture-side state jump is not a production event; the support-travel bound skips the
        // frame that follows one so a clip teleport is never read as a solver pop.
        _skipNextStep = true;
    }

    private static int Frames(Actor actor)
    {
        float length = 1f;
        var info = actor.Animator.GetCurrentAnimatorClipInfo(0);
        for (int i = 0; i < info.Length; i++) if (info[i].clip != null) length = Mathf.Max(length, info[i].clip.length);
        return Mathf.Max(30, Mathf.CeilToInt(length * 30f) + 2);
    }

    // Every requested state is resolved against the controller, so a renamed or absent state is
    // named rather than silently skipped; the two overlay states fail the run outright.
    private static string Resolve(Actor actor, string state, bool required)
    {
        if (actor.Animator.HasState(0, Animator.StringToHash(state))) return state;
        if (required) throw new Exception("the controller has no layer-0 state named '" + state + "'");
        if (!Missing.Contains(state)) Missing.Add(state);
        Debug.Log(Tag + "MISSING optional layer-0 state '" + state + "'; it is not captured");
        return null;
    }

    private static void DescribeController(Actor actor)
    {
        var animator = actor.Animator;
        var controller = animator.runtimeAnimatorController;
        Debug.Log(Tag + "CONTROLLER peer=" + actor.Peer + " name=" + controller.name + " layers=" + animator.layerCount
            + " clips=" + controller.animationClips.Length);
        for (int i = 0; i < animator.layerCount; i++)
            Debug.Log(Tag + "LAYER peer=" + actor.Peer + " index=" + i + " name=" + animator.GetLayerName(i)
                + " weight=" + F(animator.GetLayerWeight(i)));
        foreach (var parameter in animator.parameters)
            Debug.Log(Tag + "PARAM peer=" + actor.Peer + " name=" + parameter.name + " type=" + parameter.type + " default="
                + (parameter.type == AnimatorControllerParameterType.Bool ? parameter.defaultBool.ToString()
                    : parameter.type == AnimatorControllerParameterType.Float ? F(parameter.defaultFloat)
                    : parameter.type == AnimatorControllerParameterType.Int ? parameter.defaultInt.ToString() : "trigger"));
        var editorController = controller as UnityEditor.Animations.AnimatorController;
        if (editorController == null)
            Debug.Log(Tag + "STATES unresolved: the bundled controller is not an editor AnimatorController; state names are probed by hash instead");
        else
            for (int layer = 0; layer < editorController.layers.Length; layer++)
            {
                var names = new List<string>();
                Collect(editorController.layers[layer].stateMachine, string.Empty, names);
                Debug.Log(Tag + "STATES peer=" + actor.Peer + " layer=" + layer + " name=" + editorController.layers[layer].name
                    + " mask=" + (editorController.layers[layer].avatarMask == null ? "none" : editorController.layers[layer].avatarMask.name)
                    + " blending=" + editorController.layers[layer].blendingMode + " ikPass=" + editorController.layers[layer].iKPass
                    + " defaultWeight=" + F(editorController.layers[layer].defaultWeight)
                    + " count=" + names.Count + " [" + string.Join(" | ", names.ToArray()) + "]");
            }
        // The bundled controller carries no editor-side layer list, so state names are recovered by
        // probing HasState with the hash of every clip name plus a curated list. Every observed
        // shortNameHash on a capture line can therefore be named from this dump.
        var candidates = new List<string>();
        foreach (var clip in controller.animationClips)
            if (clip != null && !candidates.Contains(clip.name)) candidates.Add(clip.name);
        foreach (string extra in new[]
        {
            "StandingPatrol","StandingAimed","StandingFire","CrouchedLocomotion","CrouchFire","WalkingFire","RunningFire",
            "Locomotion","Signal","Radio","Grenade","Reload","ReloadStanding","StandingReload","RifleReload","CrouchReload",
            "Hit","HitReaction","Flinch","Death","Death0","Death1","Dead","Die","Climb","Climbing","Ladder","LadderMount",
            "LadderClimb","Rope","GuardRope","Rappel","Turn","TurnLeft","TurnRight","Idle","Fire","StandingRapidFire"
        })
            if (!candidates.Contains(extra)) candidates.Add(extra);
        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            var found = new List<string>();
            foreach (string candidate in candidates)
                if (animator.HasState(layer, Animator.StringToHash(candidate)))
                    found.Add(candidate + "#" + Animator.StringToHash(candidate));
            Debug.Log(Tag + "STATENAMES peer=" + actor.Peer + " layer=" + layer + " name=" + animator.GetLayerName(layer)
                + " resolved=" + found.Count + " [" + string.Join(" | ", found.ToArray()) + "]");
            if (layer == 0) states = found.Count;
        }
        Debug.Log(Tag + "CLIPS peer=" + actor.Peer + " ["
            + string.Join(" | ", controller.animationClips.Select(c => c == null ? "?" : c.name + "@" + F(c.length) + "s").ToArray()) + "]");
        foreach (string required in new[] { "StandingPatrol", "StandingAimed" }) Resolve(actor, required, true);
        Debug.Log(Tag + "STATEPROBE peer=" + actor.Peer + " layer-0 named states resolved=" + states);
    }

    private static void Collect(UnityEditor.Animations.AnimatorStateMachine machine, string prefix, List<string> names)
    {
        foreach (var child in machine.states)
            names.Add(prefix + child.state.name + "{" + (child.state.motion == null ? "none" : child.state.motion.name) + "}");
        foreach (var sub in machine.stateMachines) Collect(sub.stateMachine, prefix + sub.stateMachine.name + "/", names);
    }

    // ---------------------------------------------------------------- the baton pass
    private static void RunBaton(Assembly assembly, GameObject prefab)
    {
        var actor = Build(prefab, 1, true);
        var phaseType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteBatonPhase", true);
        for (int frame = 0; frame < 4; frame++)
        {
            try { _equipment.Invoke(actor.Soldier, null); }
            catch (Exception e) { Debug.Log(Tag + "UNRESOLVED baton presentation: " + (e.InnerException ?? e).Message); }
            actor.Animator.Update(Dt);
        }
        actor.Aim = Get(actor.Soldier, "_aimPose");
        actor.Human = actor.Animator.avatar != null && actor.Animator.avatar.isHuman;
        int aimLayer = (int)Prop(actor.Aim, "AimLayerIndex");
        Debug.Log(Tag + "BATON avatar=" + (actor.Animator.avatar == null ? "none" : actor.Animator.avatar.name)
            + " human=" + actor.Human + " aimLayer=" + aimLayer + " controller=" + actor.Animator.runtimeAnimatorController.name
            + " layers=" + actor.Animator.layerCount);
        Check(aimLayer == -1, "the baton loadout must not retain a rifle Aim layer, it reported " + aimLayer);
        Check(Rifle(actor) == null, "the rifle solver must not be bound on the baton loadout");
        for (int i = 0; i < actor.Animator.layerCount; i++)
            Debug.Log(Tag + "BATONLAYER index=" + i + " name=" + actor.Animator.GetLayerName(i)
                + " weight=" + F4(actor.Animator.GetLayerWeight(i)));
        var bones = actor.Root.GetComponentsInChildren<Transform>(true);
        Transform leftHand = bones.FirstOrDefault(t => t.name == "hand_L");
        Transform rightHand = bones.FirstOrDefault(t => t.name == "hand_R");
        var baton = Get(actor.Soldier, "_baton");
        object snapshot = Prop(baton, "Value");
        Type snapshotType = snapshot.GetType();
        uint sequence = 1;
        foreach (var phase in new[]
        {
            new object[]{"Ready", "Ready", (byte)0},
            new object[]{"Attack0", "Swing", (byte)0},
            new object[]{"Attack1", "Swing", (byte)1},
            new object[]{"Attack2", "Swing", (byte)2},
            new object[]{"Stowed", "Stowed", (byte)0}
        })
        {
            object value = Activator.CreateInstance(snapshotType);
            AccessTools.Field(snapshotType, "Phase").SetValue(value, Enum.Parse(phaseType, (string)phase[1]));
            AccessTools.Field(snapshotType, "Swing").SetValue(value, (byte)phase[2]);
            AccessTools.Field(snapshotType, "Sequence").SetValue(value, sequence++);
            AccessTools.Field(snapshotType, "Started").SetValue(value, Time.timeAsDouble);
            Set(baton, "m_InternalValue", value);
            for (int frame = 0; frame < 30; frame++)
            {
                try { _equipment.Invoke(actor.Soldier, null); }
                catch (Exception e) { Debug.Log(Tag + "UNRESOLVED baton presentation: " + (e.InnerException ?? e).Message); }
                _driveAim.Invoke(actor.Soldier, new object[] { false, Dt });
                actor.Animator.Update(Dt);
                _evaluate.Invoke(actor.Aim, new object[] { Dt });
                if (frame != 9 && frame != 19 && frame != 29) continue;
                captures++;
                Transform handSocket = bones.FirstOrDefault(t => t.name == "BatonHandSocket");
                Transform hipSocket = bones.FirstOrDefault(t => t.name == "BatonHipSocket");
                var model = (GameObject)Get(actor.Soldier, "_batonModel");
                var info = actor.Animator.GetCurrentAnimatorStateInfo(0);
                float batonCarry = CarryWeight(actor);
                Expect(batonCarry <= .001f, "(g) baton '" + (string)phase[0]
                    + "': the baton loadout's hands are never on cargo, so its Carry layer weight must be 0 (or the layer absent, -1); it read "
                    + F4(batonCarry));
                Debug.Log(Tag + "CAP loadout=baton peer=host label=" + (string)phase[0] + " frame=" + frame
                    + " stateHash=" + info.shortNameHash + " nt=" + F4(info.normalizedTime)
                    + " clips=" + string.Join("+", actor.Animator.GetCurrentAnimatorClipInfo(0).Select(c => c.clip == null ? "?" : c.clip.name).ToArray())
                    + " avatar=" + (actor.Animator.avatar == null ? "none" : actor.Animator.avatar.name) + " human=" + actor.Human
                    + " owner=" + _handOwner.GetValue(actor.Soldier) + " aimLayer=" + aimLayer + " sw=-1 supErr=-1 domErr=-1"
                    + " fire=" + Prop(actor.Aim, "FireReadiness") + " ik=" + Prop(actor.Aim, "IkPassObserved")
                    + " leftHandPos=" + (leftHand == null ? "unmapped" : V(leftHand.position))
                    + " leftHandRot=" + (leftHand == null ? "unmapped" : Q(leftHand.rotation))
                    + " rightHandPos=" + (rightHand == null ? "unmapped" : V(rightHand.position))
                    + " rightHandRot=" + (rightHand == null ? "unmapped" : Q(rightHand.rotation))
                    + " handSocket=" + (handSocket == null ? "absent" : V(handSocket.position) + Q(handSocket.rotation))
                    + " hipSocket=" + (hipSocket == null ? "absent" : V(hipSocket.position) + Q(hipSocket.rotation))
                    + " batonParent=" + (model == null ? "absent" : model.transform.parent.name)
                    + " batonPos=" + (model == null ? "absent" : V(model.transform.position))
                    + " batonRot=" + (model == null ? "absent" : Q(model.transform.rotation)));
            }
        }
    }

    // ---------------------------------------------------------------- #1219 E4: the stroll capability
    // The production probe (BlacksiteStrollCapabilityProbe.Resolve, a hidden Animator on the same
    // controller) against the real rifle rig playing the real controller: the selected row must be the
    // one this tree carries. Forward headings and acceleration radii written through production
    // Blend/StrollBlend must weight the run child at most MaxStrollRunWeight on the real avatar.
    // PatrolChecks separately exercises the real writer's damping while the guards turn and stop.
    // Override controllers that replace the walk children or the run child
    // must not select that row. Native animator weights only: no frame is rendered and no live
    // playtest gait is judged here.
    private static void RunStroll(Assembly assembly, GameObject prefab)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var table = assembly.GetType(ns + "BlacksiteLocomotionSpeedTable", true);
        var probe = assembly.GetType(ns + "BlacksiteStrollCapabilityProbe", true);
        var capabilityType = assembly.GetType(ns + "BlacksiteStrollCapability", true);
        var profileType = assembly.GetType(ns + "BlacksiteStrollProfile", true);
        var resolve = AccessTools.Method(probe, "Resolve");
        var cache = (System.Collections.IDictionary)AccessTools.Field(probe, "Probed").GetValue(null);
        var blend = AccessTools.Method(table, "Blend");
        var strollBlend = AccessTools.Method(table, "StrollBlend");
        float Const(string name) => (float)AccessTools.Field(table, name).GetValue(null);
        float strollSpeed = Const("StrollSpeed"), role = Const("NormalRoleSpeed"), radius = Const("StrollBlendRadius");
        float maxRun = Const("MaxStrollRunWeight"), minWalk = Const("MinStrollWalkWeight");
        var profiles = (Array)AccessTools.Field(table, "StrollProfiles").GetValue(null);
        string ProfileText(int index, string field) => (string)AccessTools.Field(profileType, field).GetValue(profiles.GetValue(index));
        int Profile(object capability) => (int)AccessTools.Field(capabilityType, "Profile").GetValue(capability);
        float CapFloat(object capability, string field) => (float)AccessTools.Field(capabilityType, field).GetValue(capability);
        string CapName(object capability) => (string)AccessTools.Property(capabilityType, "Name").GetValue(capability);

        var actor = Build(prefab, 0, true);
        var animator = actor.Animator;
        var controller = animator.runtimeAnimatorController;
        Check(controller != null && animator.HasState(0, Animator.StringToHash("StandingPatrol")),
            "#1219 E4: the real rifle controller has a StandingPatrol state");
        var clipsByName = controller.animationClips.Where(c => c != null).GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
        int failuresBefore = Failures.Count;

        cache.Clear();
        object capability = resolve.Invoke(null, new object[] { controller });
        int profile = Profile(capability);
        string walkClip = profile >= 0 ? ProfileText(profile, "WalkClip") : "none";
        string runClip = profile >= 0 ? ProfileText(profile, "RunClip") : "none";

        // What the tree carries, measured on the real rig and independently of the probe.
        var restPoint = Weights(animator, 0f, radius, 2);
        bool carriesRestWalk = Weight(restPoint, "RestWalkForward") >= .9f;
        string otherWalk = profile >= 0 ? ProfileText(profile, "OtherWalkClip") : "none";
        Debug.Log(Tag + "STROLL controller=" + controller.name + " selected=" + CapName(capability) + " walk=" + walkClip + " run=" + runClip
            + " probeWalk=" + F4(CapFloat(capability, "WalkWeight"))
            + " probeRun=" + F4(CapFloat(capability, "RunWeight")) + " straightAhead(0," + F(radius) + ")=" + Describe(restPoint));
        Expect(profile >= 0 && (!carriesRestWalk || walkClip == "RestWalkForward"),
            "#1219 E4: the probe selects actual walk children and prefers RestWalkForward when carried; selected " + walkClip + "+" + otherWalk);
        if (profile < 0) return;

        // The runtime parameters: a 1.98 m/s forward stroll under the 3.6 role, through production.
        var blendArgs = new object[] { 0f, strollSpeed, role, null, null, null };
        blend.Invoke(null, blendArgs);
        var strollArgs = new object[] { capability, blendArgs[3], blendArgs[4] };
        strollBlend.Invoke(null, strollArgs);
        float moveX = (float)strollArgs[1], moveZ = (float)strollArgs[2];
        var stroll = Weights(animator, moveX, moveZ, 4);
        Debug.Log(Tag + "STROLL runtime MoveX=" + F4(moveX) + " MoveZ=" + F4(moveZ) + " weights=" + Describe(stroll));
        Expect(Weight(stroll, runClip) <= maxRun && Weight(stroll, walkClip) >= minWalk,
            "#1219 E4: a forward stroll on the real rig weights " + runClip + " " + F4(Weight(stroll, runClip)) + " (limit " + F(maxRun)
            + ") and " + walkClip + " " + F4(Weight(stroll, walkClip)) + " (at least " + F(minWalk) + ")");
        Expect(Mathf.Abs(Weight(stroll, walkClip) - CapFloat(capability, "WalkWeight")) <= .02f
               && Mathf.Abs(Weight(stroll, runClip) - CapFloat(capability, "RunWeight")) <= .02f,
            "#1219 E4: the hidden probe animator measured the same weights as the real rig ("
            + F4(CapFloat(capability, "WalkWeight")) + "/" + F4(CapFloat(capability, "RunWeight")) + " against "
            + F4(Weight(stroll, walkClip)) + "/" + F4(Weight(stroll, runClip)) + ")");

        // Every forward heading, including the formerly failing left-to-right crossing, at
        // acceleration radii up to the stroll. The parameters here are already damped, as in production.
        float worstRun = 0f;
        for (float heading = -45f; heading <= 45f; heading += 2.5f)
        for (int radial = 1; radial <= 10; radial++)
        {
            float a = heading * Mathf.Deg2Rad, r = radius * radial / 10f;
            var headingArgs = new object[] { capability, r * Mathf.Sin(a), r * Mathf.Cos(a) };
            strollBlend.Invoke(null, headingArgs);
            var weights = Weights(animator, (float)headingArgs[1], (float)headingArgs[2], 2);
            worstRun = Mathf.Max(worstRun, Weight(weights, runClip));
        }
        Expect(worstRun <= maxRun, "#1219 E4: forward heading and acceleration sweeps never weight " + runClip + " above "
            + F(maxRun) + "; worst " + F4(worstRun));

        // #1283 S3a A1: a non-aiming patrol never leaves its stroll axis. The writer hands StrollBlend the raw
        // body-frame lateral (log vLocal (1.25, 3.13) wrote MoveX .281 and blended WalkForwardRight .59), so
        // every lateral from full left to full right, through production StrollBlend, must stay on the rest axis.
        // #1283 S3b: StandingPatrol carries only its five rest children, so the rest axis holds >= .95.
        animator.SetBool("Aiming", false);
        float worst = 2f, worstX = 0f, worstZ = 0f, maxWrittenX = 0f, maxAimed = 0f, aimedX = 0f, aimedZ = 0f;
        string aimedClip = "none";
        var worstMix = new Dictionary<string, float>();
        foreach (float rawZ in new[] { .3f, .425f, .55f })
        for (int step = -10; step <= 10; step++)
        {
            float rawX = step / 10f;
            var lateralArgs = new object[] { capability, rawX, rawZ };
            strollBlend.Invoke(null, lateralArgs);
            maxWrittenX = Mathf.Max(maxWrittenX, Mathf.Abs((float)lateralArgs[1]));
            var mix = Weights(animator, (float)lateralArgs[1], (float)lateralArgs[2], 2);
            foreach (string aimed in new[] { "WalkForwardLeft", "WalkForwardRight", "AimStrafeLeft" })
            {
                if (Weight(mix, aimed) <= maxAimed) continue;
                maxAimed = Weight(mix, aimed); aimedClip = aimed; aimedX = rawX; aimedZ = rawZ;
            }
            float rest = Weight(mix, "RifleIdle") + Weight(mix, "RestWalkForward") + Weight(mix, "RestRunForward") + Weight(mix, "RestWalkBackward");
            if (rest >= worst) continue;
            worst = rest; worstX = rawX; worstZ = rawZ; worstMix = mix;
        }
        Expect(maxWrittenX < 1e-6f && worst >= .95f && maxAimed <= .05f, $"#1283 S3b A1: a non-aiming StandingPatrol swept over MoveX -1..1 at MoveZ .3-.55 stays on the rest axis: MoveX written 0 (max {maxWrittenX:0.000000}), rest >= .95 (worst {worst:0.00} at raw ({worstX:0.00}, {worstZ:0.00}) -> {Describe(worstMix)}), each aimed clip <= .05 (max {aimedClip} {maxAimed:0.000} at raw ({aimedX:0.00}, {aimedZ:0.00}))");

        // Absent children: every row's walk clip overridden by the centre idle.
        var absent = new AnimatorOverrideController(controller) { name = "StrollAbsentChildren" };
        clipsByName.TryGetValue("RifleIdle", out AnimationClip idle);
        for (int i = 0; i < profiles.Length; i++)
            if (idle != null && clipsByName.TryGetValue(ProfileText(i, "WalkClip"), out AnimationClip named)) absent[named] = idle;
        object absentCapability = resolve.Invoke(null, new object[] { absent });
        Expect(idle != null && Profile(absentCapability) < 0, "#1219 E4: with every row's walk child replaced the probe selects nothing; it selected "
            + CapName(absentCapability));
        // No run child at (0, 1): the run clip replaced by the idle.
        if (idle != null && clipsByName.TryGetValue(runClip, out AnimationClip run))
        {
            var runless = new AnimatorOverrideController(controller) { name = "StrollRunless" };
            runless[run] = idle;
            object runlessCapability = resolve.Invoke(null, new object[] { runless });
            Expect(Profile(runlessCapability) != profile, "#1219 E4: without " + runClip + " at (0, 1) the " + CapName(capability)
                + " row is not selected; the probe selected " + CapName(runlessCapability));
            UnityEngine.Object.DestroyImmediate(runless);
        }
        UnityEngine.Object.DestroyImmediate(absent);
        cache.Clear();
        if (Failures.Count == failuresBefore)
            Debug.Log("PASS stroll capability (#1219 E4): " + controller.name + " selects " + CapName(capability) + " (" + walkClip
                + "); a 1.98 m/s forward stroll on the real rig weights " + runClip + " "
                + F4(Weight(stroll, runClip)) + " set directly and at most " + F4(worstRun) + " through forward heading/acceleration sweeps (limit "
                + F(maxRun) + ") with " + walkClip + " " + F4(Weight(stroll, walkClip))
                + "; absent and runless children are rejected."
                + " Native animator weights, not a rendered or live gait.");
    }

    private static Dictionary<string, float> Weights(Animator animator, float moveX, float moveZ, int frames)
    {
        animator.SetFloat("MoveX", moveX); animator.SetFloat("MoveZ", moveZ);
        animator.SetFloat("Speed", Mathf.Sqrt(moveX * moveX + moveZ * moveZ));
        animator.Play("StandingPatrol", 0, 0f);
        animator.Update(0f);
        for (int i = 0; i < frames; i++) animator.Update(Dt);
        Check(animator.GetCurrentAnimatorStateInfo(0).shortNameHash == Animator.StringToHash("StandingPatrol"),
            "#1219 E4: the stroll sample stayed in StandingPatrol");
        return Current(animator);
    }

    private static Dictionary<string, float> Current(Animator animator)
    {
        var weights = new Dictionary<string, float>();
        foreach (var info in animator.GetCurrentAnimatorClipInfo(0))
        {
            if (info.clip == null) continue;
            weights.TryGetValue(info.clip.name, out float sum);
            weights[info.clip.name] = sum + info.weight;
        }
        return weights;
    }

    private static float Weight(Dictionary<string, float> weights, string clip) => weights.TryGetValue(clip, out float w) ? w : 0f;

    private static string Describe(Dictionary<string, float> weights)
        => "[" + string.Join("|", weights.OrderByDescending(p => p.Value).Select(p => p.Key + ":" + F4(p.Value)).ToArray()) + "]";
}
