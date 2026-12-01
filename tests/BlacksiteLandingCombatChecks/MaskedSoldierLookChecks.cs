using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

// #1788 S3 visual half (V1-V6): the Masked a soldier turned into wears his body on every peer. Synthetic rigs mirror the
// gate's prefab facts (artifacts/.../1788-S3-masked-turn/gate/FINDINGS.md): a metarig-like Masked (root `spine`, dotted
// names, LOD SMR transforms at the vanilla (-8.25,4.47,.04) / -90X / .3704 that are NOT the mesh's bind frame, bone frames
// rolled 90 deg from the soldier's, 16.6 deg arm and 4 deg thigh bind offsets, masks/flood/glow/sticker as authored) and a
// tactical-like soldier (`_` names, no root `spine`, thighs under spine_001, visual root (0,.0154,0) x1.6932, posed live
// bones, a hidden live body, weapon/baton/helmet light/voice/colliders/animator attached), plus a mixamorig legacy rig.
// Production code runs unchanged: Request, the Masked-update tick, the pose's Apply/LateUpdate, Forget and Reset.
// Boundaries: -batchmode -nographics, so nothing is rendered and no view is inspected; the vanilla Masked/soldier components
// stay disabled (their Update needs a live round), so the metarig is posed by hand; NGO is absent, so identity is the
// NetworkObjectId field and despawn is Forget, as OnNetworkDespawn calls it.
public static class MaskedSoldierLookChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private static readonly List<string> Lines = new List<string>();
    private static object logSource;

    private struct Bone
    {
        internal readonly string Name, Parent;
        internal readonly Vector3 Position;
        internal readonly bool Skinned;
        internal Bone(string name, string parent, float x, float y, float z, bool skinned = true)
        { Name = name; Parent = parent; Position = new Vector3(x, y, z); Skinned = skinned; }
    }

    // Root-space bind positions, gate data where FINDINGS gives it (hips 1.2623, head 2.1312, head end 2.5102).
    private static readonly Bone[] MaskedSpec =
    {
        new Bone("spine", "metarig", 0f, 1.2623f, -.0637f),
        new Bone("spine.001", "spine", 0f, 1.4085f, -.0258f),
        new Bone("spine.002", "spine.001", 0f, 1.62f, -.02f),
        new Bone("spine.003", "spine.002", 0f, 1.90f, -.02f),
        new Bone("spine.004", "spine.003", 0f, 2.1312f, -.0152f),
        new Bone("spine.004_end", "spine.004", 0f, 2.5102f, -.0055f, false),
        new Bone("shoulder.L", "spine.003", .06f, 2.02f, -.02f),
        new Bone("arm.L_upper", "shoulder.L", .22f, 2.0f, -.03f),
        new Bone("arm.L_lower", "arm.L_upper", .47f, 1.78f, -.03f),
        new Bone("hand.L", "arm.L_lower", .62f, 1.55f, -.01f),
        new Bone("shoulder.R", "spine.003", -.06f, 2.02f, -.02f),
        new Bone("arm.R_upper", "shoulder.R", -.22f, 2.0f, -.03f),
        new Bone("arm.R_lower", "arm.R_upper", -.47f, 1.78f, -.03f),
        new Bone("hand.R", "arm.R_lower", -.62f, 1.55f, -.01f),
        new Bone("thigh.L", "spine", .13f, 1.171f, -.05f),
        new Bone("shin.L", "thigh.L", .13f, .70f, -.03f),
        new Bone("foot.L", "shin.L", .13f, .18f, -.06f),
        new Bone("toe.L", "foot.L", .13f, .03f, .12f),
        new Bone("thigh.R", "spine", -.13f, 1.171f, -.05f),
        new Bone("shin.R", "thigh.R", -.13f, .70f, -.03f),
        new Bone("foot.R", "shin.R", -.13f, .18f, -.06f),
        new Bone("toe.R", "foot.R", -.13f, .03f, .12f),
    };

    // Soldier: hips 1.5545, head 2.3308, head end 2.546 (FINDINGS); the '_end' leaves are skinned bones without weight.
    private static readonly Bone[] SoldierSpec =
    {
        new Bone("spine_001", "Armature", 0f, 1.5545f, -.1242f),
        new Bone("spine_002", "spine_001", 0f, 1.718f, -.12f),
        new Bone("spine_003", "spine_002", 0f, 2.051f, -.11f),
        new Bone("spine_004", "spine_003", 0f, 2.3308f, -.1058f),
        new Bone("spine_004_end", "spine_004", 0f, 2.546f, -.0983f, false),
        new Bone("shoulder_L", "spine_003", .07f, 2.27f, -.11f),
        new Bone("arm_L_upper", "shoulder_L", .25f, 2.25f, -.12f),
        new Bone("arm_L_lower", "arm_L_upper", .52f, 1.98f, -.12f),
        new Bone("hand_L", "arm_L_lower", .68f, 1.72f, -.10f),
        new Bone("shoulder_R", "spine_003", -.07f, 2.27f, -.11f),
        new Bone("arm_R_upper", "shoulder_R", -.25f, 2.25f, -.12f),
        new Bone("arm_R_lower", "arm_R_upper", -.52f, 1.98f, -.12f),
        new Bone("hand_R", "arm_R_lower", -.68f, 1.72f, -.10f),
        new Bone("thigh_L", "spine_001", .171f, 1.471f, -.12f),
        new Bone("shin_L", "thigh_L", .17f, .86f, -.10f),
        new Bone("foot_L", "shin_L", .17f, .17f, -.12f),
        new Bone("toe_L", "foot_L", .17f, .02f, .10f),
        new Bone("toe_L_end", "toe_L", .17f, .02f, .20f, false),
        new Bone("thigh_R", "spine_001", -.171f, 1.471f, -.12f),
        new Bone("shin_R", "thigh_R", -.17f, .86f, -.10f),
        new Bone("foot_R", "shin_R", -.17f, .17f, -.12f),
        new Bone("toe_R", "foot_R", -.17f, .02f, .10f),
        new Bone("toe_R_end", "toe_R", -.17f, .02f, .20f, false),
    };

    private static readonly Bone[] LegacySpec =
    {
        new Bone("mixamorig:Hips", "Armature", 0f, 1.0f, 0f),
        new Bone("mixamorig:Spine", "mixamorig:Hips", 0f, 1.3f, 0f),
        new Bone("mixamorig:Head", "mixamorig:Spine", 0f, 1.7f, 0f),
    };

    private sealed class MaskedRig
    {
        internal FixtureMasked Masked;
        internal Transform Root;
        internal readonly Dictionary<string, Transform> Bones = new Dictionary<string, Transform>();
        internal readonly Dictionary<string, Quaternion> Bind = new Dictionary<string, Quaternion>();
        internal Transform Comedy, Tragedy, Flood, Glow, GlowLight;
        internal Renderer ComedyRenderer, GlowRenderer, FloodRenderer, Sticker, Badge;
        internal Vector3 MaskBindRoot;
        internal ulong Id;
    }

    private sealed class SoldierRig
    {
        internal Component Soldier;
        internal Transform Root, Visual;
        internal SkinnedMeshRenderer Body;
        internal readonly Dictionary<string, Transform> Bones = new Dictionary<string, Transform>();
        internal readonly Dictionary<string, Quaternion> Bind = new Dictionary<string, Quaternion>();
        internal readonly Dictionary<string, Vector3> BindPosition = new Dictionary<string, Vector3>();
    }

    private static object Get(object instance, string name) => AccessTools.Field(instance.GetType(), name).GetValue(instance);
    private static void Set(object instance, string name, object value) => AccessTools.Field(instance.GetType(), name).SetValue(instance, value);
    private static object Prop(object instance, string name) => AccessTools.Property(instance.GetType(), name).GetValue(instance);
    private static object StaticProp(Type type, string name) => AccessTools.Property(type, name).GetValue(null);
    private static object Call(Type type, string name, params object[] args) => AccessTools.Method(type, name).Invoke(null, args);
    private static bool Skip() => false;
    private static void Check(bool okay, string message)
    {
        if (!okay) throw new Exception("#1788 S3 MaskedLook: " + message);
    }

    private static void CaptureLog(object sender, EventArgs args)
    {
        if (ReferenceEquals(sender, logSource)) Lines.Add(Prop(args, "Data")?.ToString() ?? "");
    }

    private static int Count(string fragment)
    {
        int count = 0;
        foreach (string line in Lines)
            if (line.Contains(fragment)) count++;
        return count;
    }

    private static object AllocationSink;

    // Two allocation meters: the Mono per-thread byte counter, and the profiler's GC.Alloc marker on this thread (the
    // Unity Test Framework's AllocatingGCMemory constraint). Either may be inert in this editor; callers prove each on a
    // control allocation first.
    private static void Measure(Action action, out long bytes, out int blocks)
    {
        var recorder = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
        recorder.enabled = false;
        recorder.FilterToCurrentThread();
        recorder.enabled = true;
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        recorder.enabled = false;
        recorder.CollectFromAllThreads();
        blocks = recorder.sampleBlockCount;
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    // Y along the bone (to its first child; a leaf keeps its parent's), Z as close to the character's forward as allowed.
    private static Dictionary<string, Quaternion> Frames(Bone[] spec)
    {
        var frames = new Dictionary<string, Quaternion>();
        var direction = new Dictionary<string, Vector3>();
        for (int i = 0; i < spec.Length; i++)
        {
            Vector3 along = Vector3.zero;
            for (int c = i + 1; c < spec.Length; c++)
                if (spec[c].Parent == spec[i].Name) { along = spec[c].Position - spec[i].Position; break; }
            if (along == Vector3.zero) along = direction.TryGetValue(spec[i].Parent, out Vector3 parent) ? parent : Vector3.up;
            direction[spec[i].Name] = along.normalized;
            Vector3 forward = Mathf.Abs(Vector3.Dot(along.normalized, Vector3.forward)) > .9f ? Vector3.down : Vector3.forward;
            frames[spec[i].Name] = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, along).normalized, along.normalized);
        }
        return frames;
    }

    private static Transform Node(string name, Transform parent, List<Object> owned)
    {
        var go = new GameObject(name);
        if (parent == null) owned.Add(go);
        else go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static void Weight(List<Vector3> vertices, List<BoneWeight> weights, Vector3 position, int bone, int other = -1, float share = 1f)
    {
        vertices.Add(position);
        weights.Add(other < 0
            ? new BoneWeight { boneIndex0 = bone, weight0 = 1f }
            : new BoneWeight { boneIndex0 = other, weight0 = 1f - share, boneIndex1 = bone, weight1 = share });
    }

    private static Mesh SkinMesh(string name, List<Vector3> rootVertices, List<BoneWeight> weights, Matrix4x4 rootToMesh, Matrix4x4[] bindposes, List<Object> owned)
    {
        var mesh = new Mesh { name = name };
        var vertices = new Vector3[rootVertices.Count];
        for (int i = 0; i < vertices.Length; i++) vertices[i] = rootToMesh.MultiplyPoint3x4(rootVertices[i]);
        mesh.vertices = vertices;
        mesh.boneWeights = weights.ToArray();
        mesh.bindposes = bindposes;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 50f);
        owned.Add(mesh);
        return mesh;
    }

    private static MaskedRig MakeMasked(string name, ulong id, Vector3 position, float yaw, List<Object> owned)
    {
        var rig = new MaskedRig { Id = id };
        rig.Root = Node(name, null, owned);
        rig.Root.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        var net = rig.Root.gameObject.AddComponent<NetworkObject>();
        AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
        rig.Masked = rig.Root.gameObject.AddComponent<FixtureMasked>();
        // NGO caches the id on every NetworkBehaviour at spawn; production reads the Masked's.
        AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(rig.Masked, id);
        // Its Update/LateUpdate need a live round; the metarig is posed by hand.
        rig.Masked.enabled = false;
        Transform model = Node("ScavengerModel", rig.Root, owned);
        model.localScale = Vector3.one * 2f;
        Transform metarig = Node("metarig", model, owned);
        metarig.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        metarig.localScale = Vector3.one * .5608f;
        var parents = new Dictionary<string, Transform> { { "metarig", metarig } };
        var frames = Frames(MaskedSpec);
        foreach (var bone in MaskedSpec)
        {
            Transform t = Node(bone.Name, parents[bone.Parent], owned);
            // The Masked's bone frames: rolled 90 deg about the bone from the soldier convention, plus the gate's
            // 16.6 deg right-arm and 4 deg thigh bind offsets, so only a root-space delta from bind can cancel them.
            Quaternion offset = Quaternion.Euler(0f, 90f, 0f);
            if (bone.Name == "arm.R_upper" || bone.Name == "arm.R_lower") offset *= Quaternion.Euler(16.6f, 0f, 0f);
            if (bone.Name.StartsWith("thigh.", StringComparison.Ordinal)) offset *= Quaternion.Euler(4f, 0f, 0f);
            Quaternion bind = frames[bone.Name] * offset;
            t.SetPositionAndRotation(rig.Root.TransformPoint(bone.Position), rig.Root.rotation * bind);
            parents[bone.Name] = t;
            rig.Bones[bone.Name] = t;
            rig.Bind[bone.Name] = bind;
        }
        Transform head = rig.Bones["spine.004"];
        rig.Comedy = Node("HeadMaskComedy", head, owned);
        rig.Tragedy = Node("HeadMaskTragedy", head, owned);
        foreach (Transform mask in new[] { rig.Comedy, rig.Tragedy })
        {
            mask.localPosition = new Vector3(-.009f, .143f, .215f);
            mask.localRotation = new Quaternion(-.0129f, 0f, 0f, .9999f);
            mask.localScale = Vector3.one * .1198f;
        }
        rig.Tragedy.gameObject.SetActive(false);
        Transform comedyMesh = Node("Mesh", rig.Comedy, owned);
        comedyMesh.gameObject.AddComponent<MeshFilter>();
        rig.ComedyRenderer = comedyMesh.gameObject.AddComponent<MeshRenderer>();
        rig.Glow = Node("EyesFilled", comedyMesh, owned);
        rig.Glow.gameObject.AddComponent<MeshFilter>();
        rig.GlowRenderer = rig.Glow.gameObject.AddComponent<MeshRenderer>();
        rig.GlowLight = Node("Point Light", rig.Comedy, owned);
        var light = rig.GlowLight.gameObject.AddComponent<Light>();
        light.enabled = false;
        rig.Flood = Node("MaskFloodParticle", head, owned);
        rig.Flood.localPosition = new Vector3(0f, .047f, .066f);
        var flood = rig.Flood.gameObject.AddComponent<ParticleSystem>();
        flood.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        rig.FloodRenderer = rig.Flood.GetComponent<ParticleSystemRenderer>();
        Transform sticker = Node("LevelSticker", rig.Bones["spine.003"], owned);
        sticker.gameObject.AddComponent<MeshFilter>();
        rig.Sticker = sticker.gameObject.AddComponent<MeshRenderer>();
        Transform badge = Node("BetaBadge", rig.Bones["spine.003"], owned);
        badge.gameObject.AddComponent<MeshFilter>();
        rig.Badge = badge.gameObject.AddComponent<MeshRenderer>();
        rig.MaskBindRoot = rig.Root.InverseTransformPoint(rig.Comedy.position);

        // The mesh's true bind frame (mesh space -> Masked root): what the vanilla LOD1 transform is not.
        Matrix4x4 meshFrame = Matrix4x4.TRS(new Vector3(0f, 2.2421f, 0f), Quaternion.Euler(-90f, 0f, 0f), Vector3.one * .1664f);
        var skin = new List<Transform>();
        foreach (var bone in MaskedSpec)
            if (bone.Skinned) skin.Add(rig.Bones[bone.Name]);
        var bindposes = new Matrix4x4[skin.Count];
        for (int j = 0; j < skin.Count; j++) bindposes[j] = skin[j].worldToLocalMatrix * rig.Root.localToWorldMatrix * meshFrame;
        var vertices = new List<Vector3>();
        var weights = new List<BoneWeight>();
        int headIndex = skin.IndexOf(head), chest = skin.IndexOf(rig.Bones["spine.003"]);
        for (int j = 0; j < skin.Count; j++) Weight(vertices, weights, rig.Root.InverseTransformPoint(skin[j].position), j);
        // The head: its face (front slab) centres on (0, 2.28, .2); a part-head vertex further forward stays out.
        foreach (var point in new[] { new Vector3(-.05f, 2.25f, .2f), new Vector3(.05f, 2.25f, .2f), new Vector3(-.05f, 2.31f, .2f), new Vector3(.05f, 2.31f, .2f),
                     new Vector3(-.2f, 2.1f, -.15f), new Vector3(.2f, 2.1f, -.15f), new Vector3(-.2f, 2.5f, -.15f), new Vector3(.2f, 2.5f, -.15f), new Vector3(0f, 2.54f, 0f) })
            Weight(vertices, weights, point, headIndex);
        Weight(vertices, weights, new Vector3(0f, 2.0f, .3f), headIndex, chest, .4f);
        Mesh mesh = SkinMesh(name + "Circle", vertices, weights, meshFrame.inverse, bindposes, owned);
        var lods = new SkinnedMeshRenderer[3];
        for (int l = 0; l < 3; l++)
        {
            Transform lod = Node("LOD" + (l + 1), model, owned);
            lod.gameObject.layer = 19;
            lod.localPosition = new Vector3(-8.2536f, 4.4740f, .0392f);
            lod.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            lod.localScale = Vector3.one * .3704f;
            lods[l] = lod.gameObject.AddComponent<SkinnedMeshRenderer>();
            lods[l].sharedMesh = mesh;
            lods[l].bones = skin.ToArray();
            lods[l].rootBone = rig.Bones["spine"];
            lods[l].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
        }
        rig.Masked.rendererLOD0 = lods[0];
        rig.Masked.rendererLOD1 = lods[1];
        rig.Masked.rendererLOD2 = lods[2];
        rig.Masked.maskTypes = new[] { rig.Comedy.gameObject, rig.Tragedy.gameObject };
        rig.Masked.maskEyesGlow = new[] { (MeshRenderer)rig.GlowRenderer };
        rig.Masked.maskEyesGlowLight = light;
        rig.Masked.maskFloodParticle = flood;
        return rig;
    }

    private static SoldierRig MakeSoldier(Assembly assembly, string name, int member, Vector3 position, float yaw, Bone[] spec, List<Object> owned)
    {
        Type soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        Type bindingType = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        var rig = new SoldierRig();
        rig.Root = Node(name, null, owned);
        rig.Root.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        rig.Soldier = rig.Root.gameObject.AddComponent(soldierType);
        ((Behaviour)rig.Soldier).enabled = false;
        var variable = Get(rig.Soldier, "_spawnState");
        var state = Prop(variable, "Value");
        Set(state, "MemberIndex", member);
        Set(variable, "m_InternalValue", state);
        rig.Visual = Node("BlacksiteVisualRoot", rig.Root, owned);
        rig.Visual.localPosition = new Vector3(0f, .0154f, 0f);
        rig.Visual.localScale = Vector3.one * 1.6932f;
        rig.Visual.gameObject.AddComponent<Animator>();
        Transform armature = Node("Armature", rig.Visual, owned);
        armature.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var parents = new Dictionary<string, Transform> { { "Armature", armature } };
        var frames = Frames(spec);
        foreach (var bone in spec)
        {
            Transform t = Node(bone.Name, parents[bone.Parent], owned);
            t.SetPositionAndRotation(rig.Root.TransformPoint(bone.Position), rig.Root.rotation * frames[bone.Name]);
            parents[bone.Name] = t;
            rig.Bones[bone.Name] = t;
            rig.Bind[bone.Name] = frames[bone.Name];
            rig.BindPosition[bone.Name] = bone.Position;
        }
        Transform meshNode = Node("Mesh", rig.Visual, owned);
        var skin = new List<Transform>();
        foreach (var bone in spec) skin.Add(rig.Bones[bone.Name]);
        var bindposes = new Matrix4x4[skin.Count];
        for (int i = 0; i < skin.Count; i++) bindposes[i] = skin[i].worldToLocalMatrix * meshNode.localToWorldMatrix;
        var vertices = new List<Vector3>();
        var weights = new List<BoneWeight>();
        for (int i = 0; i < spec.Length; i++)
            if (spec[i].Skinned) Weight(vertices, weights, spec[i].Position, i);
        int head = Array.FindIndex(spec, b => b.Name == "spine_004");
        if (head >= 0)
        {
            int chest = Array.FindIndex(spec, b => b.Name == "spine_003");
            // Face slab centred on (0, 2.40, .27); helmet top/back/brim and a part-head vertex stay out of it.
            foreach (var point in new[] { new Vector3(-.05f, 2.37f, .27f), new Vector3(.05f, 2.37f, .27f), new Vector3(-.05f, 2.43f, .27f), new Vector3(.05f, 2.43f, .27f),
                         new Vector3(0f, 2.78f, 0f), new Vector3(-.25f, 2.5f, -.3f), new Vector3(.25f, 2.5f, -.3f), new Vector3(0f, 2.6f, .2f) })
                Weight(vertices, weights, point, head);
            Weight(vertices, weights, new Vector3(0f, 2.2f, .35f), head, chest, .4f);
        }
        Matrix4x4 meshToRoot = rig.Root.worldToLocalMatrix * meshNode.localToWorldMatrix;
        rig.Body = meshNode.gameObject.AddComponent<SkinnedMeshRenderer>();
        rig.Body.sharedMesh = SkinMesh(name + "Mesh", vertices, weights, meshToRoot.inverse, bindposes, owned);
        rig.Body.bones = skin.ToArray();
        rig.Body.rootBone = skin[0];
        // CaptureAndHide has already hidden the converted body.
        rig.Body.enabled = false;

        Transform weaponRoot = null;
        if (rig.Bones.TryGetValue("hand_R", out Transform rightHand))
        {
            // Runtime attachments a converted soldier still carries in his hierarchy; none may reach the clone.
            weaponRoot = Node("BlacksiteWeaponRoot", rightHand, owned);
            weaponRoot.gameObject.AddComponent<MeshFilter>();
            weaponRoot.gameObject.AddComponent<MeshRenderer>();
            weaponRoot.gameObject.AddComponent<BoxCollider>();
            weaponRoot.gameObject.AddComponent<AudioSource>();
            Transform sling = Node("WeaponSling", weaponRoot, owned);
            var slingBone = Node("SlingBone", sling, owned);
            var slingRenderer = sling.gameObject.AddComponent<SkinnedMeshRenderer>();
            var slingMesh = new Mesh { name = "Sling", vertices = new[] { Vector3.zero }, boneWeights = new[] { new BoneWeight { boneIndex0 = 0, weight0 = 1f } }, bindposes = new[] { Matrix4x4.identity } };
            owned.Add(slingMesh);
            slingRenderer.sharedMesh = slingMesh;
            slingRenderer.bones = new[] { slingBone };
            Transform helmet = Node("BlacksiteHeadAnchor", rig.Bones["spine_004"], owned);
            helmet.gameObject.AddComponent<Light>();
            helmet.gameObject.AddComponent<AudioSource>();
            Transform baton = Node("Baton", rig.Bones["hand_L"], owned);
            baton.gameObject.AddComponent<MeshFilter>();
            baton.gameObject.AddComponent<MeshRenderer>();
            baton.gameObject.AddComponent<CapsuleCollider>();
            baton.gameObject.AddComponent<Rigidbody>().isKinematic = true;
            // Strangled: his live bones are far from bind; the look must come from his bindposes.
            rig.Bones["spine_002"].localRotation *= Quaternion.Euler(35f, 0f, 10f);
            rig.Bones["arm_R_upper"].localRotation *= Quaternion.Euler(0f, 0f, 50f);
            rig.Bones["thigh_L"].localRotation *= Quaternion.Euler(60f, 0f, 0f);
            rig.Bones["spine_001"].localPosition += new Vector3(0f, .05f, .02f);
        }
        var binding = rig.Root.gameObject.AddComponent(bindingType);
        AccessTools.Property(bindingType, "VisualRoot").SetValue(binding, rig.Visual);
        AccessTools.Property(bindingType, "WeaponRoot").SetValue(binding, weaponRoot);
        Set(rig.Soldier, "_rigBinding", binding);
        return rig;
    }

    private static Transform CloneOf(MaskedRig masked)
    {
        for (int c = 0; c < masked.Root.childCount; c++)
            if (masked.Root.GetChild(c).name.EndsWith("_MaskedLook", StringComparison.Ordinal)) return masked.Root.GetChild(c);
        return null;
    }

    private static int Clones(MaskedRig masked)
    {
        int count = 0;
        for (int c = 0; c < masked.Root.childCount; c++)
            if (masked.Root.GetChild(c).name.EndsWith("_MaskedLook", StringComparison.Ordinal)) count++;
        return count;
    }

    private static Transform Find(Transform root, string name)
    {
        if (root.name == name) return root;
        for (int c = 0; c < root.childCount; c++)
        {
            Transform found = Find(root.GetChild(c), name);
            if (found != null) return found;
        }
        return null;
    }

    private static Quaternion InRoot(Transform root, Transform t) => Quaternion.Inverse(root.rotation) * t.rotation;

    // Mapped pairs: every Masked skin bone whose '.'->'_' name the soldier has.
    private static float WorstDelta(MaskedRig masked, Transform clone, SoldierRig soldier, out string worst)
    {
        float max = 0f;
        worst = "";
        foreach (var bone in MaskedSpec)
        {
            string mapped = bone.Name.Replace('.', '_');
            if (!bone.Skinned || !soldier.Bind.ContainsKey(mapped)) continue;
            Quaternion maskedDelta = InRoot(masked.Root, masked.Bones[bone.Name]) * Quaternion.Inverse(masked.Bind[bone.Name]);
            Quaternion soldierDelta = InRoot(masked.Root, Find(clone, mapped)) * Quaternion.Inverse(soldier.Bind[mapped]);
            float angle = Quaternion.Angle(maskedDelta, soldierDelta);
            if (angle > max) { max = angle; worst = mapped; }
        }
        return max;
    }

    private static void RotateInRoot(MaskedRig masked, string bone, Quaternion delta)
    {
        Transform t = masked.Bones[bone];
        t.rotation = masked.Root.rotation * delta * Quaternion.Inverse(masked.Root.rotation) * t.rotation;
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        Type look = assembly.GetType(Ns + "MaskedSoldierLook", true);
        Type poseType = assembly.GetType(Ns + "MaskedSoldierLookPose", true);
        Type soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var harmony = new Harmony(parent.Id + ".maskedLook");
        var owned = new List<Object>();
        FieldInfo logField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "Log");
        object oldLog = logField.GetValue(null);
        EventInfo logEvent = null;
        Delegate logHandler = null;
        Lines.Clear();
        try
        {
            // Fixture actors have no NGO registration or mission to leave when they are destroyed.
            foreach (var method in new MethodBase[] { AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), AccessTools.Method(typeof(NetworkObject), "OnDestroy"),
                         AccessTools.Method(soldierType, "OnDestroy") })
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(MaskedSoldierLookChecks), nameof(Skip)));
            logSource = Activator.CreateInstance(logField.FieldType, "S3MaskedLook");
            logField.SetValue(null, logSource);
            logEvent = logField.FieldType.GetEvent("LogEvent");
            logHandler = Delegate.CreateDelegate(logEvent.EventHandlerType, AccessTools.Method(typeof(MaskedSoldierLookChecks), nameof(CaptureLog)));
            logEvent.AddEventHandler(logSource, logHandler);
            Call(look, "Reset");

            var request = AccessTools.Method(look, "Request");
            var tick = AccessTools.Method(look, "Tick");
            int Pending() => (int)StaticProp(look, "PendingCount");
            int Looks() => (int)StaticProp(look, "LookCount");
            void Ask(SoldierRig soldier, ulong id) => request.Invoke(null, new object[] { soldier.Soldier, id });
            void Tick(MaskedRig masked, float after = 0f) => tick.Invoke(null, new object[] { masked.Masked, Time.realtimeSinceStartup + after });

            // ---- map ----
            var masked = MakeMasked("LookMasked", 17880001UL, new Vector3(200f, 3f, 100f), 30f, owned);
            var soldier = MakeSoldier(assembly, "LookSoldier", 4, new Vector3(210f, 3f, 90f), 77f, SoldierSpec, owned);
            Vector3 comedyPosition = masked.Comedy.localPosition, floodPosition = masked.Flood.localPosition;
            Quaternion comedyRotation = masked.Comedy.localRotation;
            Vector3 comedyScale = masked.Comedy.localScale;
            Ask(soldier, masked.Id);
            Check(Pending() == 1 && Looks() == 0 && CloneOf(masked) == null, "map: Request queues; the look is built from the Masked's own update, after its Start");
            Tick(masked);
            Transform clone = CloneOf(masked);
            Check(Pending() == 0 && Looks() == 1 && clone != null && clone.parent == masked.Root,
                $"map: the Masked's tick builds the clone under its root; pending={Pending()} looks={Looks()} clone={(clone != null)}; lines=" + string.Join(" | ", Lines));
            var pose = clone.GetComponent(poseType);
            int copied = (int)Prop(pose, "CopiedBones"), masks = (int)Prop(pose, "MaskCount");
            Check(copied == 20, $"map: the 20 weighted soldier bones map onto the metarig ('_end' leaves stay children); copied={copied}");
            Check(Count("#1788 Masked id 17880001 wears member 4's look: 20 bones copied a frame") == 1, "map: one build line; lines=" + string.Join(" | ", Lines));
            var cloneRenderers = clone.GetComponentsInChildren<Renderer>(true);
            var cloneBody = cloneRenderers.Length == 1 ? cloneRenderers[0] as SkinnedMeshRenderer : null;
            Check(cloneBody != null && cloneBody.sharedMesh == soldier.Body.sharedMesh && cloneBody.enabled && cloneBody.bones.Length == SoldierSpec.Length
                    && cloneBody.rootBone != null && cloneBody.rootBone.name == "spine_001" && cloneBody.sharedMaterials.Length == soldier.Body.sharedMaterials.Length
                    && cloneBody.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.TwoSided && cloneBody.gameObject.layer == 19,
                "map: exactly one renderer, the soldier's own skin on cloned bones, shown (his live body is hidden), LOD0 shadows and layer");
            Check(clone.GetComponentsInChildren<Collider>(true).Length == 0 && clone.GetComponentsInChildren<Light>(true).Length == 0
                    && clone.GetComponentsInChildren<AudioSource>(true).Length == 0 && clone.GetComponentsInChildren<Rigidbody>(true).Length == 0
                    && clone.GetComponentsInChildren<Animator>(true).Length == 0 && clone.GetComponentsInChildren<ParticleSystem>(true).Length == 0
                    && clone.GetComponentsInChildren<Behaviour>(true).Length == 1 && Find(clone, "BlacksiteWeaponRoot") == null
                    && Find(clone, "BlacksiteHeadAnchor") == null && Find(clone, "Baton") == null,
                "map: no weapon, baton, helmet light, voice, collider, rigidbody, animator or particles - only the pose behaviour");
            var legacyMasked = MakeMasked("LegacyMasked", 17880002UL, new Vector3(240f, 3f, 100f), 0f, owned);
            var legacy = MakeSoldier(assembly, "LegacySoldier", 9, new Vector3(250f, 3f, 90f), 0f, LegacySpec, owned);
            Ask(legacy, legacyMasked.Id);
            Tick(legacyMasked);
            Check(Looks() == 1 && CloneOf(legacyMasked) == null && !legacyMasked.Masked.rendererLOD0.forceRenderingOff
                    && Count("#1788 Masked turn keeps the vanilla look for member 9: soldier bone 'mixamorig:Hips' has no Masked metarig counterpart.") == 1,
                "map: the mixamorig rig keeps the vanilla Masked with one reasoned line; lines=" + string.Join(" | ", Lines));
            var legacyMasked2 = MakeMasked("LegacyMasked2", 17880003UL, new Vector3(260f, 3f, 100f), 0f, owned);
            var legacy2 = MakeSoldier(assembly, "LegacySoldier2", 10, new Vector3(270f, 3f, 90f), 0f, LegacySpec, owned);
            Ask(legacy2, legacyMasked2.Id);
            Tick(legacyMasked2);
            Check(CloneOf(legacyMasked2) == null && Count("#1788 Masked turn keeps the vanilla look") == 1, "map: the fallback line is once a round");
            Debug.Log("PASS MaskedLook map (#1788 S3 V2): tactical-like rig maps 20/20 weighted bones (3 unweighted '_end' leaves ride their parents), one skin on rebuilt bones, nothing of weapon/baton/light/voice/collider/animator; mixamorig rig keeps the vanilla Masked with one line a round.");

            // ---- identity ----
            float worstAngle = 0f, worstOffset = 0f;
            foreach (var bone in SoldierSpec)
            {
                Transform t = Find(clone, bone.Name);
                worstAngle = Mathf.Max(worstAngle, Quaternion.Angle(InRoot(masked.Root, t), soldier.Bind[bone.Name]));
                worstOffset = Mathf.Max(worstOffset, Vector3.Distance(masked.Root.InverseTransformPoint(t.position), bone.Position));
            }
            Check(worstAngle <= .1f && worstOffset <= 5e-4f, $"identity: Masked at bind must put every soldier bone at its bind; worst {worstAngle:0.0000} deg, {worstOffset:0.000000} m");
            float cloneTop = masked.Root.InverseTransformPoint(Find(clone, "spine_004_end").position).y;
            float maskedTop = MaskedSpec[5].Position.y;
            Check(Mathf.Abs(cloneTop - 2.546f) <= 5e-4f && Mathf.Abs(cloneTop - maskedTop) <= .04f, $"identity: head top {cloneTop:0.0000} vs Masked {maskedTop:0.0000}");
            Debug.Log($"PASS MaskedLook identity (#1788 S3 V3/V6): Masked at bind -> 23/23 soldier bones at bind (worst {worstAngle:0.0000} deg, {worstOffset * 1000f:0.0000} mm) though his live bones are posed; "
                + $"rest head top: clone spine_004_end {cloneTop:0.0000} - Masked spine.004_end {maskedTop:0.0000} = {cloneTop - maskedTop:0.0000} m (limit .04).");

            // ---- visibility ----
            var lod0 = masked.Masked.rendererLOD0;
            Check(lod0.forceRenderingOff && masked.Masked.rendererLOD1.forceRenderingOff && masked.Masked.rendererLOD2.forceRenderingOff
                    && masked.Sticker.forceRenderingOff && masked.Badge.forceRenderingOff,
                "visibility: rendererLOD0-2 and the body badges are hidden with forceRenderingOff");
            Check(!masked.ComedyRenderer.forceRenderingOff && !masked.GlowRenderer.forceRenderingOff && !masked.FloodRenderer.forceRenderingOff,
                "visibility: the mask, its eye glow and the flood particles stay rendered");
            var apply = (Action)Delegate.CreateDelegate(typeof(Action), pose, AccessTools.Method(poseType, "Apply"));
            lod0.gameObject.layer = 23;
            lod0.enabled = false;
            apply();
            Check(cloneBody.gameObject.layer == 23 && !cloneBody.enabled, "visibility: LOD0 on layer 23 and disabled -> the clone follows");
            lod0.gameObject.layer = 19;
            lod0.enabled = true;
            apply();
            Check(cloneBody.gameObject.layer == 19 && cloneBody.enabled, "visibility: LOD0 back on layer 19 and enabled -> the clone follows");
            Vector3 faceShift = new Vector3(0f, 2.40f, .27f) - new Vector3(0f, 2.28f, .2f);
            Vector3 maskNow = masked.Root.InverseTransformPoint(masked.Comedy.position);
            string rule = (string)Prop(pose, "MaskRule");
            Check(Vector3.Distance(maskNow, masked.MaskBindRoot + faceShift) <= 1e-3f && rule.StartsWith("face-anchored", StringComparison.Ordinal)
                    && Quaternion.Angle(masked.Comedy.localRotation, comedyRotation) < .01f && masked.Comedy.localScale == comedyScale,
                $"visibility: the mask sits on the soldier face (vanilla pose + face shift), vanilla rotation and size; at {maskNow}, expected {masked.MaskBindRoot + faceShift}, rule {rule}");
            Check(masks == 3, $"visibility: the comedy and tragedy masks and the flood particles ride the head; the eye glow and its light ride their mask; driven={masks}");
            Debug.Log($"PASS MaskedLook visibility (#1788 S3 V4): LOD0-2 + sticker/badge forceRenderingOff, mask/glow/flood kept; clone follows LOD0 layer 23/19 and enabled; "
                + $"mask at {maskNow.x:0.000},{maskNow.y:0.000},{maskNow.z:0.000} = vanilla {masked.MaskBindRoot.x:0.000},{masked.MaskBindRoot.y:0.000},{masked.MaskBindRoot.z:0.000} + face shift {faceShift.x:0.000},{faceShift.y:0.000},{faceShift.z:0.000} ({rule}).");

            // ---- no allocation ----
            var afterUpdate = (Action<MaskedPlayerEnemy>)Delegate.CreateDelegate(typeof(Action<MaskedPlayerEnemy>), AccessTools.Method(look, "AfterMaskedUpdate"));
            apply();
            afterUpdate(masked.Masked);
            Action control = () => AllocationSink = new object[16];
            Action applyLoop = () => { for (int frame = 0; frame < 100; frame++) apply(); };
            Action tickLoop = () => { for (int frame = 0; frame < 100; frame++) afterUpdate(masked.Masked); };
            // Each meter first proves it sees a 16-slot array; only a live meter judges the loops.
            Measure(control, out long controlBytes, out int controlBlocks);
            Measure(applyLoop, out long applyBytes, out int applyBlocks);
            Measure(tickLoop, out long tickBytes, out int tickBlocks);
            bool bytesLive = controlBytes > 0, blocksLive = controlBlocks > 0;
            string meters = $"thread bytes: control {controlBytes} B, 100 Apply {applyBytes} B, 100 AfterMaskedUpdate {tickBytes} B; "
                + $"GC.Alloc samples: control {controlBlocks}, Apply {applyBlocks}, AfterMaskedUpdate {tickBlocks}";
            Check(bytesLive || blocksLive, "alloc: neither allocation meter saw the control allocation; " + meters);
            Check((!bytesLive || (applyBytes == 0 && tickBytes == 0)) && (!blocksLive || (applyBlocks == 0 && tickBlocks == 0)), "alloc: the per-frame path allocated; " + meters);
            int hipsSlots = ((int[])Get(pose, "_hipsSlots")).Length;
            Debug.Log($"PASS MaskedLook alloc (#1788 S3 V3/V6): {meters}; per converted Masked per frame: "
                + $"reads {1 + copied + 2 + masks} transforms (clone root rotation, {copied} metarig rotations, Masked root + hips, clone head x{masks}), "
                + $"writes {copied + hipsSlots + masks} ({copied} localRotation, {hipsSlots} hips localPosition, {masks} mask positions; renderer layer/enabled only on change).");

            // ---- delta ----
            Vector3 maskInHead = Find(clone, "spine_004").InverseTransformPoint(masked.Comedy.position);
            RotateInRoot(masked, "spine.002", Quaternion.Euler(25f, 0f, 0f));
            RotateInRoot(masked, "arm.R_upper", Quaternion.Euler(0f, 0f, -40f));
            RotateInRoot(masked, "thigh.L", Quaternion.Euler(-30f, 0f, 0f));
            masked.Bones["spine"].position += masked.Root.TransformVector(new Vector3(0f, -.2f, .1f));
            apply();
            float worst = WorstDelta(masked, clone, soldier, out string worstBone);
            float k = 1.5545f / 1.2623f;
            Vector3 hipsNow = masked.Root.InverseTransformPoint(Find(clone, "spine_001").position);
            Vector3 hipsExpected = SoldierSpec[0].Position + k * new Vector3(0f, -.2f, .1f);
            Vector3 maskInHeadNow = Find(clone, "spine_004").InverseTransformPoint(masked.Comedy.position);
            Check(worst <= .1f, $"delta: every soldier bone must take its metarig bone's root-space delta; worst {worst:0.0000} deg at {worstBone}");
            Check(Vector3.Distance(hipsNow, hipsExpected) <= 5e-4f, $"delta: hips {hipsNow} must move by k x the Masked spine delta, expected {hipsExpected}");
            Check(Vector3.Distance(maskInHead, maskInHeadNow) <= 5e-4f, "delta: the mask rides the soldier head rigidly");
            // The real player loop: LateUpdate (order 32000) applies a new pose with no direct call. Until now this Run
            // has been one synchronous call outside the player loop, so the first frame boundary may come before any
            // LateUpdate (as WitnessCaptureChecks' take notes); pose inside a player-loop frame, then let two pass.
            await NextFrame();
            RotateInRoot(masked, "spine.004", Quaternion.Euler(0f, 20f, 0f));
            await NextFrame();
            await NextFrame();
            float looped = WorstDelta(masked, clone, soldier, out string loopedBone);
            Check(looped <= .1f, $"delta: LateUpdate must copy the next pose by itself; worst {looped:0.0000} deg at {loopedBone}");
            Debug.Log($"PASS MaskedLook delta (#1788 S3 V3): spine.002 25, arm.R_upper -40, thigh.L -30 deg + hips (0,-.2,.1) -> worst root-space delta mismatch {worst:0.0000} deg "
                + $"(16.6 deg arm / 4 deg thigh / 90 deg frame offsets cancel); hips moved k={k:0.0000} x delta; mask rigid on the head; a real LateUpdate frame copied spine.004 +20 deg (worst {looped:0.0000} deg).");

            // ---- teardown with the Masked alive (soldier despawn) ----
            Call(look, "Forget", soldier.Soldier);
            Check(Looks() == 0 && !lod0.forceRenderingOff && !masked.Masked.rendererLOD1.forceRenderingOff && !masked.Masked.rendererLOD2.forceRenderingOff
                    && !masked.Sticker.forceRenderingOff && !masked.Badge.forceRenderingOff,
                "teardown: Forget restores forceRenderingOff=false on every hidden Masked renderer");
            Check(masked.Comedy.localPosition == comedyPosition && masked.Comedy.localRotation == comedyRotation && masked.Comedy.localScale == comedyScale
                    && masked.Flood.localPosition == floodPosition && masked.Tragedy.localPosition == comedyPosition,
                "teardown: Forget restores the mask, tragedy mask and flood local poses");
            await NextFrame();
            Check(clone == null && cloneBody == null && CloneOf(masked) == null, "teardown: the clone and its renderer are gone after the frame");

            // ---- the Masked destroyed under its look ----
            var doomed = MakeMasked("DoomedMasked", 17880004UL, new Vector3(300f, 3f, 100f), 0f, owned);
            var doomedSoldier = MakeSoldier(assembly, "DoomedSoldier", 5, new Vector3(310f, 3f, 90f), 0f, SoldierSpec, owned);
            Ask(doomedSoldier, doomed.Id);
            Tick(doomed);
            var doomedBody = CloneOf(doomed).GetComponentInChildren<SkinnedMeshRenderer>(true);
            Check(Looks() == 1 && doomedBody != null, "teardown: control look built");
            Object.Destroy(doomed.Root.gameObject);
            await NextFrame();
            Tick(masked);
            Check(doomedBody == null && Looks() == 0, "teardown: a destroyed Masked takes the clone renderer with it and the next tick drops the entry");
            Debug.Log("PASS MaskedLook teardown-live (#1788 S3 V5): soldier despawn (Forget) restores LOD0-2/sticker/badge and the mask/flood local poses and destroys the clone; a destroyed Masked leaves no clone renderer and the registry drops it.");

            // ---- late join ----
            var late = MakeSoldier(assembly, "LateSoldier", 6, new Vector3(330f, 3f, 90f), 0f, SoldierSpec, owned);
            Ask(late, 17880005UL);
            Tick(masked);
            Check(Pending() == 1 && Looks() == 0, "late join: a Request before its Masked spawned stays pending through other Maskeds' ticks");
            var lateMasked = MakeMasked("LateMasked", 17880005UL, new Vector3(320f, 3f, 100f), 0f, owned);
            Tick(lateMasked);
            Ask(late, lateMasked.Id);
            Tick(lateMasked);
            Check(Pending() == 0 && Looks() == 1 && Clones(lateMasked) == 1 && Count("#1788 Masked id 17880005 wears member 6's look") == 1,
                "late join: the Masked appearing builds the look once; a repeated request and tick build nothing more");
            var lost = MakeSoldier(assembly, "LostSoldier", 7, new Vector3(340f, 3f, 90f), 0f, SoldierSpec, owned);
            var lost2 = MakeSoldier(assembly, "LostSoldier2", 8, new Vector3(350f, 3f, 90f), 0f, SoldierSpec, owned);
            var expire = AccessTools.Method(look, "ExpirePending");
            Ask(lost, 17880006UL);
            Tick(masked, 10f);
            Check(Pending() == 1 && Count("did not spawn on this peer") == 0, "late join: no give-up inside the bound");
            // No Masked updates on this peer at all: the turned soldier's own Update expires the request.
            expire.Invoke(null, new object[] { Time.realtimeSinceStartup + MaskedLookGiveUp(look) + 1f });
            Check(Pending() == 0 && Count("#1788 Masked turn keeps the vanilla look for member 7: Masked id 17880006 did not spawn on this peer within 30 s.") == 1,
                "late join: the soldier-side expiry gives up a Masked that never appears, with a reasoned line; lines=" + string.Join(" | ", Lines));
            Ask(lost2, 17880007UL);
            Tick(masked, 2f * MaskedLookGiveUp(look) + 2f);
            Check(Pending() == 0 && Count("did not spawn on this peer") == 1,
                "late join: a second never-spawned id is given up by a Masked's tick with no second line this round; lines=" + string.Join(" | ", Lines));
            Debug.Log($"PASS MaskedLook late join (#1788 S3 V1): pending through foreign ticks, built once when Masked 17880005 appears, never-spawned ids given up after {MaskedLookGiveUp(look):0} s "
                + "(soldier-side expiry with no Masked updating, or any Masked's tick) with one line a round.");

            // ---- round reset ----
            Transform lateClone = CloneOf(lateMasked);
            Call(look, "Reset");
            Check(Looks() == 0 && Pending() == 0 && !lateMasked.Masked.rendererLOD0.forceRenderingOff, "reset: Reset drops every look and request and restores the Masked");
            await NextFrame();
            Check(lateClone == null, "reset: the clone is gone after the frame");
            var legacyMasked3 = MakeMasked("LegacyMasked3", 17880008UL, new Vector3(360f, 3f, 100f), 0f, owned);
            var legacy3 = MakeSoldier(assembly, "LegacySoldier3", 11, new Vector3(370f, 3f, 90f), 0f, LegacySpec, owned);
            Ask(legacy3, legacyMasked3.Id);
            Tick(legacyMasked3);
            Check(Count("has no Masked metarig counterpart") == 2, "reset: the next round may log its own fallback line; lines=" + string.Join(" | ", Lines));
            Debug.Log("PASS MaskedLook teardown (#1788 S3 V5): Forget on soldier despawn and Reset at round teardown remove every look (clone destroyed, Masked restored); the once-a-round lines reopen.");
        }
        finally
        {
            try { Call(look, "Reset"); }
            finally
            {
                if (logHandler != null) logEvent.RemoveEventHandler(logSource, logHandler);
                logField.SetValue(null, oldLog);
                for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
                harmony.UnpatchSelf();
                Lines.Clear();
                logSource = null;
            }
        }
    }

    private static float MaskedLookGiveUp(Type look) => (float)AccessTools.Field(look, "PendingGiveUpSeconds").GetValue(null);
}
