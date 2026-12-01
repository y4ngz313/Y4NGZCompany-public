using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Logger = BepInEx.Logging.Logger;
using Object = UnityEngine.Object;

// #1702 S7, #1878 D, focused -Check PestControlZap only. The candidate assembler, preview, zap effects and
// sound rig run unchanged on real frames against stand-in bodies (a multi-material cube with a
// multi-material skinned child, a disabled renderer and, when the project has the layer, a MapRadar dot)
// standing on the cage deck. The zap art is the SHIPPED PestControlZapKit from -contractsBundlePath, set on
// ContractAssetLoader the way the production loader sets it. Only AudioSource playback is recorded instead of
// rendered, as in PestControlAudio; vanilla room occlusion is disabled because this listener-only fixture has
// no StartOfRound. This proves the arcs' wiring, atlas rows, width, pooling and release, the strobe and its
// exact restore, the ash pile's size, placement, contents and lifetime, and the missing-kit path; not how the
// zap looks (Pilot frames) or sounds.
// Row g (#1878 A1b) builds a second trap with a handed lever pose the solver would not choose and
// checks the Lever stands exactly there: the assembler places the host's pose and never re-solves it.
// Row j (#1878 D3) zaps stand-ins carrying vanilla enemies' contact colliders under an oversized render
// cube and checks each pile is sized from those colliders, the same whichever way the creature faces.
public static class PestControlZapChecks
{
    private const string Namespace = "Y4NGZCompany.Contracts.PestControl.";
    private const string ArcName = "PestZapArc";
    private const string ImpactName = "PestZapImpact";
    private const string PileName = "PestZapAshPile";
    private const string KitAddress = "assets/y4ngz/contracts/pestcontrol/zap/prefabs/pestcontrolzapkit.prefab";
    private const string MissingKitWarning = "PEST_ZAP_FX zap art unavailable";
    private const float FrameSeconds = 1f / 60f;
    private const float ZapSeconds = 0.6f;
    private const float OriginTolerance = 0.05f;
    private const float EndTolerance = 0.3f;
    private const float CarryMeters = 45f;
    // Visible deck top above the preview root (PestControlZapEffects.DeckTopMeters); bodies stand on it.
    private const float DeckTop = 0.015f;
    private const string ZapAddress = "contracts/pestcontrol/pest_zap.wav";
    private static readonly int StId = Shader.PropertyToID("_EmissiveColorMap_ST");
    private static readonly List<Cue> Cues = new List<Cue>();
    private static readonly StringBuilder Dump = new StringBuilder();
    private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
    private static Transform _root;
    private static Type _occlusionType;

    private sealed class Cue
    {
        internal string Kind;
        internal AudioSource Source;
        internal AudioClip Clip;
        internal float Gain;
        internal int Frame;
        internal Vector3 World;
    }

    private sealed class Started
    {
        internal int Frame;
        internal Vector3 Point;
    }

    private sealed class Capture : ILogListener
    {
        internal readonly List<string> Lines = new List<string>();
        public void LogEvent(object sender, LogEventArgs args) => Lines.Add(args.Data == null ? "" : args.Data.ToString());
        public void Dispose() { }
    }

    /// <summary>The shipped kit's parts the rows compare against.</summary>
    private sealed class Kit
    {
        internal GameObject Prefab;
        internal float ArcWidth;
        internal Material White;
        internal Material Black;
    }

    /// <summary>
    /// A stand-in creature: the strobed renderers (a two-material cube and a three-material skinned
    /// child) and two it must never touch (a disabled renderer and, when the project defines the
    /// layer, a MapRadar dot), each with the material array it started with.
    /// </summary>
    private sealed class Body
    {
        internal GameObject Root;
        internal Renderer[] Strobed;
        internal Renderer[] Untouched;
        internal Dictionary<Renderer, Material[]> Originals = new Dictionary<Renderer, Material[]>();
    }

    /// <summary>One contact collider of a vanilla enemy prefab, in metres in the creature's root frame (root
    /// at its feet): an upright capsule (Size = diameter, height, diameter) or a box (centre and size).</summary>
    private sealed class VanillaContact
    {
        internal bool Capsule;
        internal Vector3 Centre;
        internal Vector3 Size;
    }

    private sealed class VanillaCreature
    {
        internal string Name;
        internal float Footprint;
        internal VanillaContact[] Parts;
    }

    private static VanillaContact ContactBox(float cx, float cy, float cz, float sx, float sy, float sz)
        => new VanillaContact { Centre = new Vector3(cx, cy, cz), Size = new Vector3(sx, sy, sz) };

    private static VanillaContact ContactCapsule(float cy, float radius, float height)
        => new VanillaContact { Capsule = true, Centre = new Vector3(0f, cy, 0f), Size = new Vector3(radius * 2f, height, radius * 2f) };

    // Every collider carrying EnemyAICollisionDetect in the game's own prefabs (AssetRipper export of
    // GameObject/<Name>.prefab, transform chain applied), and the footprint worked out offline from them:
    // the larger of width and depth of their union in the creature's frame. The forest giant's second box
    // is its grabbing hand, held out to the side in the prefab.
    private static readonly VanillaCreature[] VanillaCreatures =
    {
        new VanillaCreature { Name = "HoarderBug", Footprint = 0.946f, Parts = new[]
            { ContactCapsule(1.0605f, 0.4285f, 2.237f), ContactBox(0f, 1.313f, 0.3395f, 0.244f, 2.238f, 0.355f) } },
        new VanillaCreature { Name = "Crawler", Footprint = 2.183f, Parts = new[]
            { ContactBox(0f, 0.3865f, 0.289f, 1.418f, 1.415f, 1.996f), ContactBox(0f, 1.6155f, 0.708f, 1.112f, 1.347f, 1.532f) } },
        new VanillaCreature { Name = "Flowerman", Footprint = 2.048f, Parts = new[] { ContactCapsule(1.707f, 1.024f, 3.414f) } },
        new VanillaCreature { Name = "SandSpider", Footprint = 2.26f, Parts = new[]
            { ContactBox(-0.0285f, 0.5215f, 0.13f, 1.943f, 1.043f, 2.26f), ContactBox(0f, 1.5025f, 0.8405f, 1f, 1.189f, 0.775f) } },
        new VanillaCreature { Name = "ForestGiant", Footprint = 11.425f, Parts = new[]
            { ContactCapsule(2.614f, 2.072f, 7.614f), ContactBox(8.1115f, 7.9925f, 0.1015f, 2.483f, 0.723f, 1.421f) } },
        new VanillaCreature { Name = "NutcrackerEnemy", Footprint = 1.388f, Parts = new[]
            { ContactBox(0.001f, 1.8315f, 0.2665f, 0.706f, 3.677f, 1.389f) } },
    };

    /// <summary>
    /// A vanilla contact collider on a stand-in: a trigger on Enemies carrying the fixture's
    /// EnemyAICollisionDetect (FixtureCollision; this editor cannot add the installed type directly), as the
    /// prefabs carry them. The stand-in's root is its render cube, scaled non-uniformly with its centre
    /// <paramref name="rootHeight"/> above the creature's feet, so the child undoes that scale and offset:
    /// the collider sits at its prefab place, in metres, in the creature's frame.
    /// </summary>
    private static void AddContact(Transform cube, VanillaContact part, Vector3 cubeScale, float rootHeight, int layer)
    {
        var host = new GameObject(part.Capsule ? "ContactCapsule" : "ContactBox");
        host.layer = layer;
        host.transform.SetParent(cube, false);
        var inverse = new Vector3(1f / cubeScale.x, 1f / cubeScale.y, 1f / cubeScale.z);
        host.transform.localScale = inverse;
        host.transform.localPosition = Vector3.Scale(part.Centre - Vector3.up * rootHeight, inverse);
        if (part.Capsule)
        {
            var capsule = host.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = part.Size.x * 0.5f;
            capsule.height = part.Size.y;
            capsule.isTrigger = true;
        }
        else
        {
            var box = host.AddComponent<BoxCollider>();
            box.size = part.Size;
            box.isTrigger = true;
        }
        host.AddComponent<FixtureCollision>();
    }

    private static OccludeAudio AddOcclusion(GameObject owner)
    {
        var occlusion = (OccludeAudio)owner.AddComponent(_occlusionType);
        // Vanilla Update dereferences StartOfRound at its periodic room check; keep the real
        // profile/propagation driver but do not run that unrelated game-scene dependency.
        occlusion.enabled = false;
        return occlusion;
    }

    private static IEnumerable<CodeInstruction> BridgeOcclusion(IEnumerable<CodeInstruction> input)
    {
        int replacements = 0;
        foreach (CodeInstruction instruction in input)
        {
            if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(GameObject)
                && method.Name == nameof(GameObject.AddComponent) && method.IsGenericMethod
                && method.GetGenericArguments()[0] == typeof(OccludeAudio))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(PestControlZapChecks), nameof(AddOcclusion));
                replacements++;
            }
            yield return instruction;
        }
        Check(replacements == 1, "fixture", "native OccludeAudio attachment boundary changed: " + replacements);
    }

    private static bool OneShot(AudioSource __instance, AudioClip clip, float volumeScale)
        => Record("OneShot", __instance, clip, volumeScale);

    private static bool Play(AudioSource __instance) => Record("Play", __instance, __instance.clip, 1f);
    private static bool Stop(AudioSource __instance) => Record("Stop", __instance, __instance.clip, 1f);

    private static bool Record(string kind, AudioSource source, AudioClip clip, float gain)
    {
        if (_root == null || !source.transform.IsChildOf(_root)) return true;
        Cues.Add(new Cue
        {
            Kind = kind, Source = source, Clip = clip, Gain = gain,
            Frame = Time.frameCount, World = source.transform.position
        });
        Debug.Log("PEST_ZAP_CUE kind=" + kind + " source=" + source.name + " clip=" + (clip != null ? clip.name : "null")
            + " volumeScale=" + F(gain) + " frame=" + Time.frameCount + " world=" + V(source.transform.position));
        return false;
    }

    private static void Check(bool condition, string row, string message)
    {
        if (!condition) throw new Exception("FAIL PestControlZap " + row + ": " + message);
    }

    private static void Pass(string row, string message)
    {
        Dump.AppendLine("PEST_ZAP_DUMP PASS " + row + ": " + message);
        Debug.Log("PASS PestControlZap " + row + ": " + message);
    }

    private static string F(float value) => value.ToString("0.######", CultureInfo.InvariantCulture);
    private static string V(Vector3 value) => "(" + F(value.x) + "," + F(value.y) + "," + F(value.z) + ")";
    private static object Call(object instance, string method, params object[] arguments)
        => AccessTools.Method(instance.GetType(), method).Invoke(instance, arguments);

    private static Action Subscribe(object instance, string name, Delegate handler)
    {
        EventInfo signal = instance.GetType().GetEvent(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Check(signal != null, "fixture", "preview must declare the " + name + " event");
        signal.GetAddMethod(true).Invoke(instance, new object[] { handler });
        return () => signal.GetRemoveMethod(true).Invoke(instance, new object[] { handler });
    }

    // Row d's allocation bracket around PestControlZapEffects.Update: static, argument-free and allocation-free,
    // so the Harmony wrapper adds nothing to what it measures.
    private static Unity.Profiling.ProfilerRecorder s_gcInFrame;
    private static long s_updateStart;
    private static long s_updateAllocated;
    private static int s_updates;
    private static int s_allocatingUpdates;

    private static void UpdateStarted() => s_updateStart = s_gcInFrame.CurrentValue;

    private static void UpdateEnded()
    {
        long moved = s_gcInFrame.CurrentValue - s_updateStart;
        s_updates++;
        if (moved > 0)
        {
            s_updateAllocated += moved;
            s_allocatingUpdates++;
        }
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static async Task AdvanceTo(float target)
    {
        float deadline = Time.realtimeSinceStartup + 60f;
        while (Time.time < target)
        {
            Check(Time.realtimeSinceStartup < deadline, "fixture", "play-mode clock did not advance");
            await NextFrame();
        }
    }

    private static void CopyAudioBundle(Assembly assembly)
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, "-companyAssembly");
        Check(index >= 0 && index + 1 < arguments.Length, "fixture", "candidate -companyAssembly is required");
        const string fileName = "y4ngz-contracted-audio.bundle";
        string source = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(arguments[index + 1])), fileName);
        string destination = Path.Combine(Path.GetDirectoryName(assembly.Location), fileName);
        Check(File.Exists(source), "fixture", "build the candidate with its audio sidecar beside the DLL: " + source);
        // PrepareFixture rewrites the candidate DLL into its isolated fixture directory; the real
        // synchronous loader resolves beside that DLL, so carry the candidate sidecar with it.
        if (!string.Equals(source, destination, StringComparison.OrdinalIgnoreCase)) File.Copy(source, destination, true);
    }

    private static bool IsOn(LineRenderer line) => line != null && line.enabled && line.gameObject.activeInHierarchy;

    // The arcs are the pooled "PestZapArc" clones of the kit's Arc that PestControlZapEffects parents to its
    // own transform, which is the preview root (the effects are a component on the preview object).
    private static List<LineRenderer> Arcs(Transform root)
        => root.GetComponentsInChildren<LineRenderer>(true)
            .Where(line => line.gameObject.name == ArcName && line.transform.parent == root).ToList();

    private static List<LineRenderer> EnabledArcs(Transform root) => Arcs(root).Where(IsOn).ToList();
    private static int LineRendererCount(Transform root) => root.GetComponentsInChildren<LineRenderer>(true).Length;

    private static List<Transform> Children(Transform root, string name)
        => root.Cast<Transform>().Where(child => child.name == name).ToList();

    private static bool GlowOn(Transform impact)
    {
        Light glow = impact.Find("Glow") != null ? impact.Find("Glow").GetComponent<Light>() : null;
        return glow != null && glow.enabled && glow.gameObject.activeInHierarchy;
    }

    private static int ActivePiles(Transform root) => Children(root, PileName).Count(pile => pile.gameObject.activeInHierarchy);

    private static Body MakeBody(Transform parent, Transform root, string name, Vector3 local, Vector3 size)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        Object.DestroyImmediate(cube.GetComponent<Collider>());
        cube.transform.SetParent(parent, false);
        cube.transform.position = root.TransformPoint(local);
        cube.transform.localScale = size;
        var renderer = cube.GetComponent<MeshRenderer>();
        Mesh mesh = cube.GetComponent<MeshFilter>().sharedMesh;
        Shader shader = renderer.sharedMaterial != null ? renderer.sharedMaterial.shader
            : Shader.Find("HDRP/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Hidden/InternalErrorShader");
        Material Make(string label) => new Material(shader) { name = name + label };
        renderer.sharedMaterials = new[] { Make("A"), Make("B") };

        var skin = new GameObject("Skin");
        skin.transform.SetParent(cube.transform, false);
        skin.transform.localScale = new Vector3(0.8f, 0.5f, 0.8f);
        var skinned = skin.AddComponent<SkinnedMeshRenderer>();
        skinned.sharedMesh = mesh;
        skinned.sharedMaterials = new[] { Make("C"), Make("D"), Make("E") };

        Renderer Extra(string label, bool enabled, int layer)
        {
            var child = new GameObject(label);
            child.transform.SetParent(cube.transform, false);
            child.transform.localScale = Vector3.one * 0.3f;
            child.layer = layer;
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var extra = child.AddComponent<MeshRenderer>();
            extra.sharedMaterial = Make(label);
            extra.enabled = enabled;
            return extra;
        }

        var untouched = new List<Renderer> { Extra("Hidden", false, 0) };
        int radar = LayerMask.NameToLayer("MapRadar");
        if (radar >= 0) untouched.Add(Extra("RadarDot", true, radar));

        var body = new Body { Root = cube, Strobed = new Renderer[] { renderer, skinned }, Untouched = untouched.ToArray() };
        foreach (Renderer each in body.Strobed.Concat(body.Untouched)) body.Originals[each] = each.sharedMaterials;
        return body;
    }

    /// <summary>The strobed renderers' bounds, the same set the effects measure the creature by.</summary>
    private static Bounds BoundsOf(Body body)
    {
        Bounds bounds = body.Strobed[0].bounds;
        foreach (Renderer renderer in body.Strobed) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    /// <summary>"white" or "black" when every slot of every strobed renderer shows that kit material, "original" when each has its own array back.</summary>
    private static string StrobeState(Body body, Kit kit)
    {
        bool white = true, black = true;
        foreach (Renderer renderer in body.Strobed)
        {
            Material[] shown = renderer.sharedMaterials;
            if (shown.Length != body.Originals[renderer].Length) return "resized";
            white &= shown.All(m => m == kit.White);
            black &= shown.All(m => m == kit.Black);
        }
        if (white) return "white";
        if (black) return "black";
        return Restored(body, body.Strobed) ? "original" : "mixed";
    }

    private static bool Restored(Body body, IEnumerable<Renderer> renderers)
        => renderers.All(renderer => renderer.sharedMaterials.SequenceEqual(body.Originals[renderer]));

    private static bool RestoredAll(Body body) => Restored(body, body.Strobed.Concat(body.Untouched));

    private static Kit LoadKit(Assembly assembly, out AssetBundle owned)
    {
        owned = null;
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-contractsBundlePath");
        Check(index >= 0 && index + 1 < args.Length, "fixture",
            "the zap rows run the shipped PestControlZapKit: pass -ContractsBundlePath and -EquipmentBundlePath to RunNative.ps1");
        AssetBundle bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(KitAddress));
        if (bundle == null)
        {
            bundle = owned = AssetBundle.LoadFromFile(args[index + 1]);
            Check(bundle != null, "fixture", "lgucontracts.bundle does not load from " + args[index + 1]);
        }
        var prefab = bundle.LoadAsset<GameObject>(KitAddress);
        Check(prefab != null, "fixture", "lgucontracts.bundle has no " + KitAddress + "; rebuild it with PestControlZapAssetBuilder");
        var arc = prefab.transform.Find("Arc")?.GetComponent<LineRenderer>();
        var white = prefab.transform.Find("FlashWhite")?.GetComponent<MeshRenderer>()?.sharedMaterial;
        var black = prefab.transform.Find("FlashBlack")?.GetComponent<MeshRenderer>()?.sharedMaterial;
        Check(arc != null && white != null && black != null && white != black, "fixture", "the shipped kit lacks Arc or the flash materials");
        return new Kit { Prefab = prefab, ArcWidth = arc.widthMultiplier, White = white, Black = black };
    }

    private static Transform[] Winches(Transform root)
    {
        // The same exact-name, first-match rule the preview and the sound rig resolve heads with.
        var winches = new Transform[4];
        foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
            for (int i = 0; i < 4; i++)
                if (winches[i] == null && part.name == "Winch" + i) winches[i] = part;
        Check(winches.All(w => w != null), "fixture", "real assembler must provide Winch0..Winch3");
        return winches;
    }

    /// <summary>What one zap showed over its window, for the rows that judge it as a whole.</summary>
    private sealed class Watch
    {
        internal readonly Dictionary<LineRenderer, HashSet<int>> Rows = new Dictionary<LineRenderer, HashSet<int>>();
        internal string LastStrobe;
        internal int StrobeChanges;
        internal bool SawWhite;
        internal bool SawBlack;
        internal float PileShownAt = -1f;
        internal float MoundScale;
    }

    private sealed class Zapped
    {
        internal Body Body;
        internal Vector3 StartScale;
        internal Bounds StartBounds;
        internal float At;
        internal Transform Pile;
        internal Watch Watch;
    }

    // One frame of a zap: exactly four enabled arcs, a bijection with the winch heads at position 0, every end
    // within the (live) body bounds + 0.3 m, the kit's authored width (never scaled by the creature), one
    // 8-row atlas row each and no two alike, one impact with its light on, the body uniformly white or black on
    // the strobe phase of this or the previous frame (the check may run before or after the effects' Update),
    // nothing else on the body strobed, and the creature's pile hidden before the collapse and only growing after.
    private static void CheckArcFrame(string row, Transform root, Body body, Transform[] winches, Kit kit, Watch watch,
        Transform pile, float t, Func<float, bool> isWhite, float collapseAt, string label)
    {
        List<LineRenderer> on = EnabledArcs(root);
        Check(on.Count == 4, row, label + ": expected exactly 4 enabled arcs under the preview root, got " + on.Count);
        Bounds reach = BoundsOf(body);
        reach.Expand(EndTolerance * 2f);
        var claimed = new bool[4];
        var rows = new HashSet<int>();
        for (int b = 0; b < on.Count; b++)
        {
            LineRenderer arc = on[b];
            Check(arc.useWorldSpace && arc.positionCount >= 2, row, label + ": arc must be a world-space line of at least two points");
            Check(Mathf.Abs(arc.widthMultiplier - kit.ArcWidth) <= 1e-5f && arc.widthCurve.keys.All(key => Mathf.Abs(key.value - 1f) <= 1e-5f),
                row, label + ": arc " + b + " width " + F(arc.widthMultiplier) + " is not the kit's authored " + F(kit.ArcWidth));
            Check(arc.sharedMaterial != null && arc.HasPropertyBlock(), row, label + ": arc " + b + " has no material or no atlas-row block");
            arc.GetPropertyBlock(Block);
            Vector4 st = Block.GetVector(StId);
            int frame = Mathf.RoundToInt(st.w * 8f);
            Check(Mathf.Abs(st.x - 1f) < 1e-5f && Mathf.Abs(st.y - 0.125f) < 1e-5f && Mathf.Abs(st.w - frame / 8f) < 1e-5f
                && frame >= 0 && frame < 8, row, label + ": arc " + b + " shows no single row of the 8-row atlas: _EmissiveColorMap_ST=" + st);
            Check(rows.Add(frame), row, label + ": two arcs show atlas row " + frame + " on the same frame");
            if (!watch.Rows.TryGetValue(arc, out HashSet<int> seen)) watch.Rows[arc] = seen = new HashSet<int>();
            seen.Add(frame);

            Vector3 first = arc.GetPosition(0);
            Vector3 last = arc.GetPosition(arc.positionCount - 1);
            int match = -1;
            for (int w = 0; w < winches.Length; w++)
            {
                if (Vector3.Distance(first, winches[w].position) > OriginTolerance) continue;
                Check(match < 0, row, label + ": arc " + b + " starts on two winch heads at once");
                match = w;
            }
            Check(match >= 0, row, label + ": arc " + b + " position 0 " + V(first) + " is not within " + F(OriginTolerance) + " m of any Winch0..3");
            Check(!claimed[match], row, label + ": Winch" + match + " has two arcs");
            claimed[match] = true;
            Check(reach.Contains(last), row, label + ": arc " + b + " end " + V(last) + " is outside the body bounds expanded by "
                + F(EndTolerance) + " m (" + V(reach.min) + " .. " + V(reach.max) + ")");
            Dump.AppendLine("PEST_ZAP_DUMP row=" + row + " " + label + " frame=" + Time.frameCount + " t=" + F(t)
                + " arc=" + b + " winch=" + match + " atlasRow=" + frame + " width=" + F(arc.widthMultiplier)
                + " first=" + V(first) + " last=" + V(last) + " bodyScale=" + F(body.Root.transform.localScale.y));
        }
        Check(claimed.All(c => c), row, label + ": every Winch0..3 must have an arc");

        List<Transform> lit = Children(root, ImpactName).Where(GlowOn).ToList();
        Check(lit.Count == 1, row, label + ": expected one impact with its light on, got " + lit.Count);
        Check(reach.Contains(lit[0].position), row, label + ": the impact " + V(lit[0].position) + " is off the body");

        string strobe = StrobeState(body, kit);
        Check(strobe == "white" || strobe == "black", row, label + ": the body is " + strobe + ", not uniformly white or black, at t=" + F(t));
        bool shownWhite = strobe == "white";
        bool now = isWhite(t), before = isWhite(Mathf.Max(0f, t - FrameSeconds));
        Check(shownWhite == now || shownWhite == before, row, label + ": the body shows " + strobe + " at t=" + F(t)
            + " but the strobe phase says " + (now ? "white" : "black"));
        Check(Restored(body, body.Untouched), row, label + ": a disabled or radar renderer was strobed");
        if (watch.LastStrobe != null && watch.LastStrobe != strobe) watch.StrobeChanges++;
        watch.LastStrobe = strobe;
        watch.SawWhite |= shownWhite;
        watch.SawBlack |= !shownWhite;
        Dump.AppendLine("PEST_ZAP_DUMP row=" + row + " " + label + " t=" + F(t) + " strobe=" + strobe);

        Check(pile != null, row, label + ": the zap made no ash pile for its creature");
        bool shown = pile.gameObject.activeSelf;
        if (t < collapseAt - FrameSeconds) Check(!shown, row, label + ": the ash pile shows at t=" + F(t) + ", before the collapse at " + F(collapseAt));
        if (t > collapseAt + FrameSeconds) Check(shown, row, label + ": the ash pile is still hidden at t=" + F(t) + ", after the collapse at " + F(collapseAt));
        if (shown)
        {
            if (watch.PileShownAt < 0f) watch.PileShownAt = t;
            float mound = pile.Find("Mound").localScale.x;
            Check(mound >= watch.MoundScale - 1e-6f, row, label + ": the ash pile shrank from " + F(watch.MoundScale) + " to " + F(mound));
            watch.MoundScale = mound;
        }
    }

    // After the window: the pile shows under the body's start centre, on the deck top, sized as the timeline says
    // for this creature, holding only a mesh and particle systems (no collider, scan node, grabbable or obstacle).
    private static void CheckPile(string row, Transform root, Zapped zapped, float expected)
    {
        Transform pile = zapped.Pile;
        Check(pile != null && pile.gameObject.activeInHierarchy, row, "no ash pile shows after the window");
        Vector3 centre = zapped.StartBounds.center;
        float deckY = root.TransformPoint(new Vector3(0f, DeckTop, 0f)).y;
        Check(Mathf.Abs(pile.position.x - centre.x) <= 0.02f && Mathf.Abs(pile.position.z - centre.z) <= 0.02f, row,
            "the pile " + V(pile.position) + " is not under the body centre " + V(centre));
        Check(Mathf.Abs(pile.position.y - deckY) <= 0.02f, row, "the pile stands at y=" + F(pile.position.y) + ", not on the deck top " + F(deckY));
        MeshRenderer[] meshes = pile.GetComponentsInChildren<MeshRenderer>(true);
        Check(meshes.Length == 1 && meshes[0].enabled, row, "the pile must show exactly one mesh, got " + meshes.Length);
        // Measured in the pile's own (yawed) frame: a world AABB of a rotated, not-quite-round mound reads
        // up to 1.4x wider than the mound is.
        Bounds local = meshes[0].GetComponent<MeshFilter>().sharedMesh.bounds;
        Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = local.center + Vector3.Scale(local.extents,
                new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
            Vector3 inPile = pile.InverseTransformPoint(meshes[0].transform.TransformPoint(point));
            lo = Vector3.Min(lo, inPile);
            hi = Vector3.Max(hi, inPile);
        }
        float width = Mathf.Max(hi.x - lo.x, hi.z - lo.z) * pile.lossyScale.x;
        Bounds bounds = meshes[0].bounds;
        Check(width >= expected * 0.85f && width <= expected * 1.25f, row,
            "the pile is " + F(width) + " m across; the timeline sizes this creature's pile at " + F(expected) + " m");
        Check(Mathf.Abs(bounds.min.y - pile.position.y) <= 0.03f, row, "the pile mesh's bottom " + F(bounds.min.y) + " is off its floor point " + F(pile.position.y));
        Check(pile.GetComponentsInChildren<Collider>(true).Length == 0, row, "the pile carries a collider");
        var allowed = new HashSet<Type> { typeof(Transform), typeof(MeshFilter), typeof(MeshRenderer), typeof(ParticleSystem), typeof(ParticleSystemRenderer) };
        string[] extra = pile.GetComponentsInChildren<Component>(true)
            .Where(component => component == null || !allowed.Contains(component.GetType()))
            .Select(component => component == null ? "<missing script>" : component.GetType().Name).ToArray();
        Check(extra.Length == 0, row, "the pile carries " + string.Join(", ", extra) + "; it must be decoration only");
        Dump.AppendLine("PEST_ZAP_DUMP row=" + row + " pile=" + V(pile.position) + " width=" + F(width) + " expected=" + F(expected)
            + " deckY=" + F(deckY) + " shownAt=" + F(zapped.Watch.PileShownAt));
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".pest-control-zap");
        var subscriptions = new List<Action>();
        var started = new List<Started>();
        var owned = new GameObject("PestZapFixture");
        float oldCaptureDelta = Time.captureDeltaTime;
        var oldRandom = UnityEngine.Random.state;
        GameObject[] oldListeners = Object.FindObjectsOfType<AudioListener>()
            .Select(listener => listener.gameObject).Distinct().ToArray();
        Cues.Clear();
        Dump.Clear();
        string dumpPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../pest-control-zap-dump.txt"));
        Type loader = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        Type effectsType = assembly.GetType(Namespace + "PestControlZapEffects", true);
        Type bootstrap = assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true);
        PropertyInfo kitProperty = AccessTools.Property(loader, "PestControlZapKitPrefab");
        FieldInfo warnedField = AccessTools.Field(effectsType, "_kitWarned");
        FieldInfo checkedField = AccessTools.Field(effectsType, "_kitChecked");
        FieldInfo logField = AccessTools.Field(bootstrap, "Log");
        Check(kitProperty != null && warnedField != null && checkedField != null && logField != null, "fixture",
            "ContractAssetLoader.PestControlZapKitPrefab, PestControlZapEffects._kitWarned/_kitChecked and ContractsBootstrap.Log must exist");
        object savedKit = kitProperty.GetValue(null);
        object savedWarned = warnedField.GetValue(null);
        var savedLog = (ManualLogSource)logField.GetValue(null);
        var logSource = savedLog ?? new ManualLogSource("PestControlZapChecks");
        var capture = new Capture();
        bool addedSource = false, addedListener = false;
        AssetBundle ownedBundle = null;
        try
        {
            Check(StartOfRound.Instance == null, "fixture", "listener fallback requires no round singleton");
            foreach (GameObject previousListener in oldListeners) previousListener.SetActive(false);
            Time.captureDeltaTime = FrameSeconds;
            await NextFrame();
            CopyAudioBundle(assembly);
            Kit kit = LoadKit(assembly, out ownedBundle);
            kitProperty.SetValue(null, kit.Prefab);
            checkedField.SetValue(null, false);
            _occlusionType = typeof(FixtureRound).Assembly.GetType("FixtureOccludeAudio", true);
            Type spatial = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractSpatialAudio", true);
            harmony.Patch(AccessTools.Method(spatial, "ApplyCarryProfileCore"),
                transpiler: new HarmonyMethod(typeof(PestControlZapChecks), nameof(BridgeOcclusion)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip), typeof(float) }),
                prefix: new HarmonyMethod(typeof(PestControlZapChecks), nameof(OneShot)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.Play), Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(PestControlZapChecks), nameof(Play)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.Stop), Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(PestControlZapChecks), nameof(Stop)));

            Type assembler = assembly.GetType(Namespace + "PestControlTrapAssembler", true);
            MethodInfo build = AccessTools.Method(assembler, "Build");
            MonoBehaviour BuildTrap(string name, Vector3 centre, float yaw)
            {
                // The assembler places the lever at the pose it is given and solves none (row g). This is the
                // pose the floorless fixture used to fall back to: local +Z, 2.75 m past the edge, at the floor.
                Vector3 lever = centre + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (3f * 0.5f + 2.75f);
                var built = (MonoBehaviour)build.Invoke(null, new object[] { owned.transform, name, centre, yaw, 3f, 4f, false, lever, yaw });
                Check(built != null, "fixture", "real noninteractive assembler must return a preview for " + name);
                return built;
            }

            var preview = BuildTrap("PestZapTrap", new Vector3(13f, 2f, -9f), 37f);
            _root = preview.transform;
            Type timeline = assembly.GetType(Namespace + "PestControlZapTimeline", true);
            float minScale = (float)AccessTools.Field(timeline, "MinScale").GetValue(null);
            Check(minScale > 0f && minScale < 0.01f, "fixture", "PestControlZapTimeline.MinScale must be a small positive floor: " + F(minScale));
            float hz = (float)AccessTools.Field(timeline, "ElectrocuteFlashHz").GetValue(null);
            MethodInfo isFlashWhite = AccessTools.Method(timeline, "IsFlashWhite");
            int flashPhases = (int)AccessTools.Method(timeline, "FlashPhaseCount").Invoke(null, new object[] { ZapSeconds });
            MethodInfo pileDiameter = AccessTools.Method(timeline, "AshPileDiameter");
            float collapseAt = (float)AccessTools.Method(timeline, "ScaleOutStart").Invoke(null, new object[] { ZapSeconds });
            float minPile = (float)AccessTools.Field(timeline, "AshPileMinDiameter").GetValue(null);
            float maxPile = (float)AccessTools.Field(timeline, "AshPileMaxDiameter").GetValue(null);
            float maxFall = (float)AccessTools.Field(timeline, "AshFallMaxWidth").GetValue(null);
            Func<float, bool> isWhite = t => (bool)isFlashWhite.Invoke(null, new object[] { t, ZapSeconds });
            float PileFor(Bounds bounds) => (float)pileDiameter.Invoke(null, new object[] { Mathf.Max(bounds.size.x, bounds.size.z) });
            Transform[] winches = Winches(_root);

            var listenerObject = new GameObject("PestZapListener");
            listenerObject.transform.SetParent(owned.transform, false);
            listenerObject.AddComponent<AudioListener>();
            listenerObject.transform.position = _root.TransformPoint(new Vector3(0f, 1.6f, 3.5f));

            Type rigType = assembly.GetType(Namespace + "PestControlTrapSoundRig", true);
            object rig = AccessTools.Method(rigType, "Attach").Invoke(null, new object[] { preview, CarryMeters });
            var zapSource = (AudioSource)AccessTools.Property(rigType, "ZapSource").GetValue(rig);
            Check(zapSource != null && zapSource.name == "PestZapAudio" && zapSource.transform.parent == _root,
                "fixture", "attach must create the PestZapAudio emitter under the trap root");
            Type audio = assembly.GetType(Namespace + "PestControlTrapAudio", true);
            var zapClip = (AudioClip)AccessTools.Property(audio, "ZapClip").GetValue(null);
            Type audioLoader = assembly.GetType("Y4NGZCompany.Assets.CompressedContractAudio", true);
            var audioBundle = (AssetBundle)AccessTools.Property(audioLoader, "Bundle").GetValue(null);
            AudioClip bundled = audioBundle != null ? audioBundle.LoadAsset<AudioClip>(ZapAddress) : null;

            var onStarted = (Action<Vector3>)(point =>
            {
                started.Add(new Started { Frame = Time.frameCount, Point = point });
                Debug.Log("PEST_ZAP_EVENT ZapStarted frame=" + Time.frameCount + " point=" + V(point));
            });
            subscriptions.Add(Subscribe(preview, "ZapStarted", onStarted));

            Type state = preview.GetType().GetNestedType("TrapMotionState", BindingFlags.Public | BindingFlags.NonPublic);
            // The cage is down when a capture zaps; Dropped also stops the Rest-state fence sway.
            Call(preview, "SnapTo", Enum.Parse(state, "Dropped"));
            await NextFrame();
            await NextFrame();
            Check(Arcs(_root).Count == 0, "fixture", "no arc may exist before the first zap (the effects are created lazily)");
            int baseLines = LineRendererCount(_root);
            MethodInfo playZap = AccessTools.Method(preview.GetType(), "PlayZap", new[] { typeof(Transform), typeof(float) });
            Check(playZap != null, "fixture", "preview must declare PlayZap(Transform, float)");
            // A 1 m tall stand-in standing on the deck top.
            Vector3 centreLocal = new Vector3(0f, 0.5f + DeckTop, 0f);
            Vector3 standard = new Vector3(0.6f, 1f, 0.6f);
            var zapFrames = new List<int>();

            // Runs one zap: play, check every frame until checkSeconds (default: the end of the window), return.
            async Task<Zapped> Zap(string row, MonoBehaviour trap, Transform[] heads, Body body, string label,
                float checkSeconds = -1f)
            {
                Transform root = trap.transform;
                var pilesBefore = new HashSet<Transform>(Children(root, PileName));
                var zapped = new Zapped
                {
                    Body = body, StartBounds = BoundsOf(body), StartScale = body.Root.transform.localScale,
                    At = Time.time, Watch = new Watch()
                };
                zapFrames.Add(Time.frameCount);
                playZap.Invoke(trap, new object[] { body.Root.transform, ZapSeconds });
                zapped.Pile = Children(root, PileName).FirstOrDefault(pile => !pilesBefore.Contains(pile))
                    ?? Children(root, PileName).LastOrDefault();
                CheckArcFrame(row, root, body, heads, kit, zapped.Watch, zapped.Pile, 0f, isWhite, collapseAt, label + " first-frame");
                float last = zapped.At + (checkSeconds > 0f ? checkSeconds : ZapSeconds - 3f * FrameSeconds);
                while (Time.time < last)
                {
                    await NextFrame();
                    if (Time.time >= last) break;
                    float t = Time.time - zapped.At;
                    CheckArcFrame(row, root, body, heads, kit, zapped.Watch, zapped.Pile, t, isWhite, collapseAt, label);
                }
                return zapped;
            }

            // Every arc changed atlas row over the window, and the body strobed at the named rate.
            void CheckWindow(string row, Zapped zapped)
            {
                foreach (var seen in zapped.Watch.Rows)
                    Check(seen.Value.Count >= 4, row, "an arc showed only " + seen.Value.Count + " atlas row(s) over the window; the arcs must change frame to frame");
                // Each phase lasts at least half a cycle (10 frames at 3 Hz), so every change is seen.
                int expected = flashPhases - 1;
                Check(zapped.Watch.SawWhite && zapped.Watch.SawBlack && zapped.Watch.StrobeChanges == expected, row,
                    "the body changed colour " + zapped.Watch.StrobeChanges + " times over the window; " + F(hz) + " Hz in "
                    + F(ZapSeconds) + " s gives " + flashPhases + " phases, so " + expected);
            }

            // (a)(b)(c)
            Body body1 = MakeBody(owned.transform, _root, "PestZapBody1", centreLocal, standard);
            var one = await Zap("b", preview, winches, body1, "zap1");
            Check(started.Count == 1, "a", "ZapStarted must have fired exactly once for the first PlayZap, got " + started.Count);
            Check(started[0].Frame == zapFrames[0], "a", "ZapStarted must fire inside PlayZap, on the PlayZap frame");
            Check(one.StartBounds.Contains(started[0].Point), "a", "ZapStarted point " + V(started[0].Point)
                + " is outside the body bounds " + V(one.StartBounds.min) + " .. " + V(one.StartBounds.max));
            Check(Arcs(_root).Count == 4 && LineRendererCount(_root) - baseLines == 4, "b",
                "the first zap must create exactly 4 arc LineRenderers under the preview root, no other line");
            Check(Children(_root, ImpactName).Count == 1, "b", "the first zap must create exactly one impact");
            CheckWindow("b", one);
            Pass("b", "exactly 4 enabled arcs on every frame of the window, each from its Winch0..3 head (<= 0.05 m) into the body bounds + 0.3 m, "
                + "at the kit's authored width " + F(kit.ArcWidth) + " m, each on its own row of the 8-row atlas and changing rows over the window, "
                + "one lit impact on the body; the body strobed uniformly white/black, " + one.Watch.StrobeChanges + " changes over "
                + flashPhases + " phases at " + F(hz) + " Hz");

            await AdvanceTo(one.At + ZapSeconds + 3f * FrameSeconds);
            Check(started.Count == 1, "a", "ZapStarted must still have fired exactly once after the window, got " + started.Count);
            Pass("a", "ZapStarted fired once, at the PlayZap frame, with a point inside the body bounds");
            Check(EnabledArcs(_root).Count == 0, "c", EnabledArcs(_root).Count + " arc(s) still enabled after the window");
            Check(Children(_root, ImpactName).All(impact => !GlowOn(impact)), "c", "the impact light is still on after the window");
            Vector3 scaleAfter = one.Body.Root.transform.localScale;
            Check(scaleAfter.x <= one.StartScale.x * minScale * 1.01f && scaleAfter.y <= one.StartScale.y * minScale * 1.01f
                && scaleAfter.z <= one.StartScale.z * minScale * 1.01f && scaleAfter.y > 0f, "c",
                "body scale after the window " + V(scaleAfter) + " must be <= MinScale (" + F(minScale) + ") x start " + V(one.StartScale));
            Check(RestoredAll(body1), "c", "the body's renderers do not have their own material arrays back after the window");
            Check(one.Watch.PileShownAt >= collapseAt - FrameSeconds && one.Watch.PileShownAt <= collapseAt + 2f * FrameSeconds, "c",
                "the pile appeared at t=" + F(one.Watch.PileShownAt) + ", not as the body began to collapse at " + F(collapseAt));
            CheckPile("c", _root, one, PileFor(one.StartBounds));
            Dump.AppendLine("PEST_ZAP_DUMP row=c frame=" + Time.frameCount + " bodyScale=" + V(scaleAfter) + " startScale=" + V(one.StartScale)
                + " minScale=" + F(minScale));
            Pass("c", "no arc and no impact light after the window; the body is held at MinScale x its start scale; every renderer (two-material mesh, "
                + "three-material skinned) has its own material array back and the disabled/radar renderers were never touched; one ash pile appeared at t="
                + F(one.Watch.PileShownAt) + " s under the body on the deck, " + F(PileFor(one.StartBounds)) + " m across, mesh and particles only");
            var firstArcs = new HashSet<LineRenderer>(Arcs(_root));
            Transform firstImpact = Children(_root, ImpactName).Single();

            // (d) and the allocation check. Harmony brackets every real PestControlZapEffects.Update of the second
            // zap's window (strobe swaps, surges, arc frame changes, the pile appearing and growing) with reads of
            // the profiler's "GC Allocated In Frame" counter. The counter is trusted only if 2000 two-slot arrays
            // move it by 16 KB or more; under this editor's Mono GC.GetAllocatedBytesForCurrentThread does not count
            // and the Mono heap's used size moves only by whole heap blocks.
            const int ProbeArrays = 2000;
            s_gcInFrame = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
            var probeKeep = new object[ProbeArrays];
            long probeBefore = s_gcInFrame.CurrentValue;
            for (int i = 0; i < ProbeArrays; i++) probeKeep[i] = new object[2];
            long probeMoved = s_gcInFrame.CurrentValue - probeBefore;
            bool counterWorks = probeMoved >= 16 * 1024 && probeKeep[ProbeArrays - 1] != null;
            s_updates = 0;
            s_allocatingUpdates = 0;
            s_updateAllocated = 0;
            MethodInfo effectsUpdate = AccessTools.Method(effectsType, "Update");
            harmony.Patch(effectsUpdate, prefix: new HarmonyMethod(typeof(PestControlZapChecks), nameof(UpdateStarted)),
                postfix: new HarmonyMethod(typeof(PestControlZapChecks), nameof(UpdateEnded)));
            Body body2 = MakeBody(owned.transform, _root, "PestZapBody2", centreLocal + new Vector3(0.3f, 0f, -0.3f), standard);
            var two = await Zap("d", preview, winches, body2, "zap2");
            Check(started.Count == 2 && started[1].Frame == zapFrames[1] && two.StartBounds.Contains(started[1].Point), "d",
                "the second PlayZap must raise its own ZapStarted from inside its body");
            List<LineRenderer> pooled = Arcs(_root);
            Check(pooled.Count == 4 && LineRendererCount(_root) - baseLines == 4 && pooled.All(firstArcs.Contains), "d",
                "the second zap must reuse the pool: 4 arc LineRenderers, the same instances as the first, got " + pooled.Count
                + " (" + (LineRendererCount(_root) - baseLines) + " new line renderers)");
            Check(Children(_root, ImpactName).Count == 1 && Children(_root, ImpactName)[0] == firstImpact, "d", "the second zap must reuse the first zap's impact");
            await AdvanceTo(two.At + ZapSeconds + 3f * FrameSeconds);
            harmony.Unpatch(effectsUpdate, HarmonyPatchType.All, harmony.Id);
            s_gcInFrame.Dispose();
            Check(EnabledArcs(_root).Count == 0, "d", EnabledArcs(_root).Count + " arc(s) still enabled after the second window");
            Check(Arcs(_root).Count == 4 && LineRendererCount(_root) - baseLines == 4, "d", "the pool must still hold exactly 4 arcs after the second window");
            Check(Children(_root, PileName).Count == 2 && ActivePiles(_root) == 2 && one.Pile != two.Pile, "d",
                "two zapped creatures must leave two piles (one each), got " + Children(_root, PileName).Count);
            Check(RestoredAll(body2), "d", "the second body's renderers do not have their own materials back");
            int windowFrames = Mathf.FloorToInt(ZapSeconds / FrameSeconds);
            Check(s_updates >= windowFrames, "d", "only " + s_updates + " zap Updates ran over the " + windowFrames + "-frame window");
            bool logSet = logField.GetValue(null) != null;
            Dump.AppendLine("PEST_ZAP_DUMP row=d counterWorks=" + counterWorks + " probeMovedBytes=" + probeMoved + " updates=" + s_updates
                + " allocatingUpdates=" + s_allocatingUpdates + " allocatedBytes=" + s_updateAllocated + " bepinexLogSet=" + logSet);
            Check(counterWorks, "d", "allocation cannot be measured: the profiler's GC counter moved " + probeMoved
                + " bytes for " + ProbeArrays + " small arrays");
            Check(s_updateAllocated == 0, "d", s_allocatingUpdates + " of " + s_updates
                + " zap Updates over the second window allocated, " + s_updateAllocated + " bytes in all");
            Pass("d", "a second zap on a fresh body reuses the same 4 pooled arcs and the impact, releases them after its window and leaves its own pile "
                + "(2 piles for 2 creatures); its " + s_updates + " zap Updates (strobe swaps, surges, arc frames, pile) allocated 0 bytes on the "
                + "profiler's GC counter, which 2000 small arrays moved by " + probeMoved
                + (logSet ? "" : " (ContractsBootstrap.Log unset, so the pile's one Info line per zap is not counted)"));

            // (e)
            Body body3 = MakeBody(owned.transform, _root, "PestZapBody3", centreLocal + new Vector3(-0.3f, 0f, 0.3f), standard);
            var three = await Zap("e", preview, winches, body3, "zap3", 0.2f);
            Check(EnabledArcs(_root).Count == 4, "e", "the third zap must be drawing 4 arcs mid-window before its body is destroyed");
            Object.Destroy(three.Body.Root);
            int destroyedAt = Time.frameCount;
            int releasedAfter = -1;
            for (int i = 1; i <= 4 && releasedAfter < 0; i++)
            {
                await NextFrame();
                if (EnabledArcs(_root).Count == 0 && Children(_root, ImpactName).All(impact => !GlowOn(impact))) releasedAfter = Time.frameCount - destroyedAt;
            }
            Check(releasedAfter >= 0 && releasedAfter <= 3, "e", "arcs and the impact light must be released within 3 frames of the body's destruction; "
                + EnabledArcs(_root).Count + " arc(s) still enabled after 4 frames");
            Check(Arcs(_root).Count == 4 && LineRendererCount(_root) - baseLines == 4, "e", "releasing a destroyed body's arcs must not grow the pool");
            await AdvanceTo(three.At + ZapSeconds + 3f * FrameSeconds);
            Check(EnabledArcs(_root).Count == 0, "e", "no arc may come back after the destroyed body's window would have ended");
            Check(three.Pile != null && !three.Pile.gameObject.activeSelf && ActivePiles(_root) == 2, "e",
                "a creature destroyed before its collapse must leave no pile showing");
            Dump.AppendLine("PEST_ZAP_DUMP row=e releasedFramesAfterDestroy=" + releasedAfter);
            Pass("e", "destroying the body mid-window released its arcs and light within " + releasedAfter + " frame(s) and showed no pile");

            // (f) Needs the zap master in the sidecar bundle the candidate was built with.
            Check(bundled != null, "f", "pest_zap.wav (" + ZapAddress + ") is not in the candidate's y4ngz-contracted-audio.bundle; rebuild the sidecar bundle first");
            Check(zapClip == bundled, "f", "PestControlTrapAudio.ZapClip must be the bundle's pest_zap.wav asset");
            Cue[] zaps = Cues.Where(cue => cue.Kind == "OneShot" && cue.Source == zapSource).ToArray();
            Check(zaps.Length == 3, "f", "expected one zap one-shot on PestZapAudio per PlayZap (3), got " + zaps.Length);
            for (int i = 0; i < zaps.Length; i++)
            {
                Check(zaps[i].Clip == bundled, "f", "zap " + i + " must play the bundled pest_zap.wav, not a fallback");
                Check(zaps[i].Frame == started[i].Frame && Vector3.Distance(zaps[i].World, started[i].Point) < 0.001f, "f",
                    "zap " + i + " must play on the ZapStarted frame from the body centre " + V(started[i].Point) + ", got " + V(zaps[i].World));
                Dump.AppendLine("PEST_ZAP_DUMP row=f zap=" + i + " clip=" + zaps[i].Clip.name + " frame=" + zaps[i].Frame
                    + " world=" + V(zaps[i].World) + " volumeScale=" + F(zaps[i].Gain));
            }
            Check(Cues.Where(cue => cue.Kind == "OneShot").All(cue => cue.Source == zapSource), "f", "no other emitter may play during a zap");
            Pass("f", "each ZapStarted plays exactly one bundled pest_zap.wav one-shot on PestZapAudio, on that frame, from the body centre");

            // (g) #1878 A1b. Every peer builds the lever at the host's replicated pose and solves none of
            // its own. Handed pose: 1.3 m off the cage's -X side, yaw 90, which the solver never produces
            // (it only places +Z slots facing outward), over level floor with a blocker on the +Z
            // preferred slot. A build that re-solved would put the Lever on the +Z side instead.
            Vector3 leverRowCenter = new Vector3(60f, 0f, 60f);
            const float leverRowFootprint = 3f;
            const float leverRowYaw = 90f;
            GameObject LeverRowBox(string name, Vector3 position, Vector3 size)
            {
                var box = new GameObject(name);
                box.transform.SetParent(owned.transform, false);
                box.transform.position = position;
                box.AddComponent<BoxCollider>().size = size;
                return box;
            }
            LeverRowBox("PestLeverRowFloor", leverRowCenter + Vector3.down * 0.5f, new Vector3(20f, 1f, 20f));
            LeverRowBox("PestLeverRowBlocker", leverRowCenter + new Vector3(0f, 0.75f, leverRowFootprint * 0.5f + 2.75f),
                new Vector3(1f, 1.5f, 1f));
            Physics.SyncTransforms();
            Vector3 leverRowHanded = leverRowCenter + Vector3.left * (leverRowFootprint * 0.5f + 1.3f);
            Type cageSite = assembly.GetType(Namespace + "PestControlCageSite", true);
            object[] solve = { leverRowCenter, 0f, leverRowFootprint, null, null, null, null, null };
            bool solved = (bool)AccessTools.Method(cageSite, "TryResolveLeverPose").Invoke(null, solve);
            string solverPose = solved
                ? V((Vector3)solve[4]) + " yaw " + F(((Quaternion)solve[5]).eulerAngles.y)
                : "none (the solver refused every slot)";
            var leverTrap = (MonoBehaviour)build.Invoke(null, new object[]
                { owned.transform, "PestLeverPoseTrap", leverRowCenter, 0f, leverRowFootprint, 4f, false, leverRowHanded, leverRowYaw });
            Check(leverTrap != null, "g", "real noninteractive assembler must return a preview for the handed pose");
            Transform[] levers = leverTrap.GetComponentsInChildren<Transform>(true).Where(part => part.name == "Lever").ToArray();
            Check(levers.Length == 1, "g", "the built trap must hold exactly one Lever transform, got " + levers.Length);
            Vector3 builtLever = levers[0].position;
            Quaternion builtRotation = levers[0].rotation;
            string poses = "passed pose " + V(leverRowHanded) + " yaw " + F(leverRowYaw)
                + ", built pose " + V(builtLever) + " yaw " + F(builtRotation.eulerAngles.y)
                + ", solver pose " + solverPose;
            Dump.AppendLine("PEST_ZAP_DUMP row=g " + poses);
            Check(!solved || Vector3.Distance((Vector3)solve[4], leverRowHanded) > 1f, "g",
                "fixture: the solver itself picks the passed pose, so the row cannot tell a re-solve apart; " + poses);
            Check(Vector3.Distance(builtLever, leverRowHanded) <= 0.001f
                && Quaternion.Angle(builtRotation, Quaternion.Euler(0f, leverRowYaw, 0f)) <= 0.1f, "g",
                "the Lever was not built at the passed pose (<= 1 mm, <= 0.1 deg); " + poses);
            Pass("g", "the Lever stands at the passed pose (<= 1 mm, <= 0.1 deg), not where the solver would put it; " + poses);

            // (h) #1878 D2/D3 on a second trap (no sound rig). A zap restarted on the same creature gives it its own
            // materials back and leaves one pile; a large and a small creature get piles at the named maximum and
            // minimum while their arcs keep the authored width; destroying the trap mid-collapse (round reset)
            // restores the creature's materials and takes every arc, impact and pile with it.
            var trap2 = BuildTrap("PestZapTrap2", new Vector3(40f, 2f, -9f), 0f);
            Transform root2 = trap2.transform;
            Call(trap2, "SnapTo", Enum.Parse(state, "Dropped"));
            await NextFrame();
            await NextFrame();
            Transform[] winches2 = Winches(root2);
            Body restart = MakeBody(owned.transform, root2, "PestZapRestart", centreLocal, standard);
            var restarted = await Zap("h", trap2, winches2, restart, "restart", 0.1f);
            playZap.Invoke(trap2, new object[] { restart.Root.transform, ZapSeconds });
            float restartAt = Time.time;
            await AdvanceTo(restartAt + ZapSeconds + 3f * FrameSeconds);
            Check(RestoredAll(restart), "h", "a creature zapped twice does not have its own materials back after the second window");
            Check(Children(root2, PileName).Count == 1 && ActivePiles(root2) == 1 && Children(root2, PileName)[0] == restarted.Pile, "h",
                "a creature zapped twice must keep one pile, got " + Children(root2, PileName).Count);

            Body large = MakeBody(owned.transform, root2, "PestZapLarge", new Vector3(0f, 0.9f + DeckTop, 0f), new Vector3(2.4f, 1.8f, 2.4f));
            var big = await Zap("h", trap2, winches2, large, "large");
            await AdvanceTo(big.At + ZapSeconds + 3f * FrameSeconds);
            CheckPile("h", root2, big, maxPile);
            Body small = MakeBody(owned.transform, root2, "PestZapSmall", new Vector3(0.9f, 0.2f + DeckTop, 0.9f), new Vector3(0.3f, 0.4f, 0.3f));
            var little = await Zap("h", trap2, winches2, small, "small");
            await AdvanceTo(little.At + ZapSeconds + 3f * FrameSeconds);
            CheckPile("h", root2, little, minPile);
            Check(Mathf.Abs(PileFor(big.StartBounds) - maxPile) < 1e-5f && Mathf.Abs(PileFor(little.StartBounds) - minPile) < 1e-5f, "h",
                "fixture: the large and small stand-ins must reach the pile clamps");

            Body cancelled = MakeBody(owned.transform, root2, "PestZapCancelled", new Vector3(-0.9f, 0.5f + DeckTop, -0.9f), standard);
            var cut = await Zap("h", trap2, winches2, cancelled, "cancel", collapseAt + 0.1f);
            Check(cut.Pile != null && cut.Pile.gameObject.activeSelf && StrobeState(cancelled, kit) != "original", "h",
                "the cancelled zap must be strobing with its pile showing when the trap goes");
            int scenePiles = Object.FindObjectsOfType<Transform>(true).Count(part => part.name == PileName);
            Object.Destroy(trap2.gameObject);
            await NextFrame();
            await NextFrame();
            Check(trap2 == null, "h", "the second trap was not destroyed");
            Check(RestoredAll(cancelled), "h", "destroying the trap mid-zap left the creature without its own materials");
            int leftPiles = Object.FindObjectsOfType<Transform>(true).Count(part => part.name == PileName);
            int leftArcs = Object.FindObjectsOfType<Transform>(true).Count(part => part.name == ArcName || part.name == ImpactName);
            Check(leftPiles == Children(_root, PileName).Count && leftPiles == scenePiles - 4 && leftArcs == 5, "h",
                "the destroyed trap's arcs, impact and 4 piles must go with it (piles " + scenePiles + " -> " + leftPiles + ", arcs+impacts left " + leftArcs + ")");
            Pass("h", "a restarted zap restores the creature exactly and keeps one pile; a 2.4 m creature's pile is " + F(maxPile)
                + " m and a 0.3 m one's " + F(minPile) + " m, their arcs at the authored width on every frame; destroying the trap mid-collapse "
                + "restored the creature's materials and removed its arcs, impact and every pile");

            // (j) #1878 D3. The pile is sized from the creature's body as the game measures it (the colliders
            // carrying EnemyAICollisionDetect), not from render bounds: vanilla skinned meshes carry authored
            // bounds several times the creature (in game a hoarding bug's read 3.7 m across, so its pile came out
            // at the 1.6 m maximum). Each stand-in carries one vanilla enemy's contact colliders under a 3.7 m-wide
            // render cube, and is zapped facing 0 and 37 degrees. The zap's PEST_ZAP_FX line must report that
            // enemy's offline footprint from its contacts, and the pile must show at the timeline's size for it.
            logField.SetValue(null, logSource);
            if (!Logger.Sources.Contains(logSource)) { Logger.Sources.Add(logSource); addedSource = true; }
            Logger.Listeners.Add(capture); addedListener = true;
            var trap4 = BuildTrap("PestZapTrap4", new Vector3(100f, 2f, -9f), 0f);
            Transform root4 = trap4.transform;
            Call(trap4, "SnapTo", Enum.Parse(state, "Dropped"));
            await NextFrame();
            await NextFrame();
            int enemiesLayer = Math.Max(0, LayerMask.NameToLayer("Enemies"));
            var renderSize = new Vector3(3.7f, 1f, 3.7f);
            float renderPile = (float)pileDiameter.Invoke(null, new object[] { renderSize.x });
            Check(VanillaCreatures.Count(c => (float)pileDiameter.Invoke(null, new object[] { c.Footprint }) < renderPile - 0.3f) >= 2, "fixture",
                "at least two vanilla stand-ins must get a pile well under the render cube's " + F(renderPile) + " m, or the row cannot tell the measures apart");
            var footprintPattern = new System.Text.RegularExpressions.Regex(@"footprint=([0-9.]+) footprintFrom=(\w+) pileDiameter=([0-9.]+)");
            var sized = new List<string>();
            foreach (VanillaCreature creature in VanillaCreatures)
            {
                float expectedPile = (float)pileDiameter.Invoke(null, new object[] { creature.Footprint });
                foreach (float yaw in new[] { 0f, 37f })
                {
                    string name = "PestZapVanilla" + creature.Name + (int)yaw;
                    Body body = MakeBody(owned.transform, root4, name, centreLocal, renderSize);
                    Transform cube = body.Root.transform;
                    cube.rotation = root4.rotation * Quaternion.Euler(0f, yaw, 0f);
                    foreach (VanillaContact part in creature.Parts) AddContact(cube, part, renderSize, centreLocal.y - DeckTop, enemiesLayer);
                    var pilesBefore = new HashSet<Transform>(Children(root4, PileName));
                    int linesBefore = capture.Lines.Count;
                    var zapped = new Zapped { Body = body, StartBounds = BoundsOf(body), StartScale = cube.localScale, At = Time.time, Watch = new Watch() };
                    playZap.Invoke(trap4, new object[] { cube, ZapSeconds });
                    zapped.Pile = Children(root4, PileName).FirstOrDefault(pile => !pilesBefore.Contains(pile));
                    Check(zapped.Pile != null, "j", name + ": the zap made no ash pile");
                    // The falling ash two frames into the collapse, the body still near full size: a square box
                    // (the pile's random yaw cannot turn an oblong one off the creature), never wider than the
                    // creature or the cap; the forest giant's 11.4 m reach is held at the cap.
                    await AdvanceTo(zapped.At + collapseAt + 2f * FrameSeconds);
                    Vector3 fall = zapped.Pile.Find("AshFall").GetComponent<ParticleSystem>().shape.scale;
                    Check(Mathf.Abs(fall.x - fall.z) <= 0.001f && fall.x <= Mathf.Min(creature.Footprint, maxFall) + 0.01f, "j", name
                        + ": the falling ash spans " + F(fall.x) + " x " + F(fall.z) + " m; it must be square and no wider than the creature's "
                        + F(creature.Footprint) + " m or the " + F(maxFall) + " m cap");
                    if (creature.Footprint >= 2f * maxFall)
                        Check(Mathf.Abs(fall.x - maxFall) <= 0.01f, "j", name + ": the falling ash of a " + F(creature.Footprint)
                            + " m creature spans " + F(fall.x) + " m, not the " + F(maxFall) + " m cap");
                    await AdvanceTo(zapped.At + ZapSeconds + 3f * FrameSeconds);
                    string line = capture.Lines.Skip(linesBefore).FirstOrDefault(l => l.Contains("PEST_ZAP_FX enemy='" + name + "'"));
                    Check(line != null, "j", name + ": the zap logged no PEST_ZAP_FX line");
                    var match = footprintPattern.Match(line);
                    Check(match.Success, "j", name + ": the PEST_ZAP_FX line reports no footprint, footprintFrom and pileDiameter: " + line);
                    float footprint = float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                    float diameter = float.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                    Dump.AppendLine("PEST_ZAP_DUMP row=j " + name + " yaw=" + F(yaw) + " expectedFootprint=" + F(creature.Footprint)
                        + " expectedPile=" + F(expectedPile) + " line=" + line);
                    Check(match.Groups[2].Value == "contacts", "j", name + ": the footprint came from " + match.Groups[2].Value + ", not the contact colliders");
                    Check(Mathf.Abs(footprint - creature.Footprint) <= 0.01f, "j", name + " facing " + F(yaw) + ": footprint " + F(footprint)
                        + " m, but its contact colliders span " + F(creature.Footprint) + " m (the render cube spans " + F(renderSize.x) + " m)");
                    Check(Mathf.Abs(diameter - expectedPile) <= 0.01f, "j", name + ": pile " + F(diameter) + " m, the timeline sizes a "
                        + F(creature.Footprint) + " m creature's at " + F(expectedPile) + " m");
                    CheckPile("j", root4, zapped, expectedPile);
                    if (yaw == 0f) sized.Add(creature.Name + " " + F(footprint) + " m -> " + F(diameter) + " m");
                }
            }
            // A contact collider with no size (a modded prefab's placeholder) is no measure of the body: the
            // render cube sizes the pile, not the 0.35 m minimum a zero footprint would give.
            Body zeroBody = MakeBody(owned.transform, root4, "PestZapZeroContact", centreLocal, renderSize);
            Transform zeroCube = zeroBody.Root.transform;
            zeroCube.rotation = root4.rotation;
            AddContact(zeroCube, ContactBox(0f, 0.5f, 0f, 0f, 0f, 0f), renderSize, centreLocal.y - DeckTop, enemiesLayer);
            int zeroLinesBefore = capture.Lines.Count;
            float zeroAt = Time.time;
            playZap.Invoke(trap4, new object[] { zeroCube, ZapSeconds });
            await AdvanceTo(zeroAt + ZapSeconds + 3f * FrameSeconds);
            string zeroLine = capture.Lines.Skip(zeroLinesBefore).FirstOrDefault(l => l.Contains("PEST_ZAP_FX enemy='PestZapZeroContact'"));
            Check(zeroLine != null, "j", "PestZapZeroContact: the zap logged no PEST_ZAP_FX line");
            var zeroMatch = footprintPattern.Match(zeroLine);
            Check(zeroMatch.Success, "j", "PestZapZeroContact: the PEST_ZAP_FX line reports no footprint, footprintFrom and pileDiameter: " + zeroLine);
            Dump.AppendLine("PEST_ZAP_DUMP row=j PestZapZeroContact line=" + zeroLine);
            float zeroFootprint = float.Parse(zeroMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            float zeroPile = float.Parse(zeroMatch.Groups[3].Value, CultureInfo.InvariantCulture);
            Check(zeroMatch.Groups[2].Value == "renderers" && zeroFootprint >= renderSize.x - 0.01f && Mathf.Abs(zeroPile - renderPile) <= 0.01f, "j",
                "a zero-size contact collider must leave the size to the " + F(renderSize.x) + " m render cube (pile " + F(renderPile)
                + " m); the line says footprint " + F(zeroFootprint) + " m from " + zeroMatch.Groups[2].Value + ", pile " + F(zeroPile) + " m");
            Pass("j", "piles are sized from the creature's contact colliders, never its 3.7 m render cube, and read the same facing 0 and 37 degrees: "
                + string.Join(", ", sized) + " (footprint -> pile, clamped to " + F(minPile) + ".." + F(maxPile) + " m); the falling ash is square and at most "
                + F(maxFall) + " m wide (the forest giant's at the cap); a zero-size contact collider leaves the size to the render cube ("
                + F(zeroFootprint) + " m -> " + F(zeroPile) + " m)");

            // (i) #1878 D1b. No kit: one warning for the session, the zap still shrinks the body on time, and nothing
            // is drawn or strobed. A fresh trap, so no pooled clone of the real kit can stand in. The log capture
            // row j set up stays on.
            kitProperty.SetValue(null, null);
            warnedField.SetValue(null, false);
            var trap3 = BuildTrap("PestZapTrap3", new Vector3(70f, 2f, -9f), 0f);
            Transform root3 = trap3.transform;
            var startedBare = new List<int>();
            subscriptions.Add(Subscribe(trap3, "ZapStarted", (Action<Vector3>)(point => startedBare.Add(Time.frameCount))));
            for (int i = 0; i < 2; i++)
            {
                Body bare = MakeBody(owned.transform, root3, "PestZapBare" + i, centreLocal + new Vector3(0.4f * i, 0f, 0f), standard);
                Vector3 bareScale = bare.Root.transform.localScale;
                float at = Time.time;
                playZap.Invoke(trap3, new object[] { bare.Root.transform, ZapSeconds });
                await AdvanceTo(at + 0.2f);
                Check(RestoredAll(bare), "i", "a zap without the kit strobed the creature");
                await AdvanceTo(at + ZapSeconds + 3f * FrameSeconds);
                Vector3 bareAfter = bare.Root.transform.localScale;
                Check(bareAfter.y <= bareScale.y * minScale * 1.01f && bareAfter.y > 0f, "i",
                    "without the kit the body must still be held at MinScale after the window, got " + V(bareAfter));
            }
            string[] warnings = capture.Lines.Where(line => line.Contains(MissingKitWarning)).ToArray();
            Check(warnings.Length == 1, "i", "expected exactly one '" + MissingKitWarning + "' warning for two zaps, got " + warnings.Length);
            Check(startedBare.Count == 2, "i", "ZapStarted (the zap sound) must still fire for each zap without the kit, got " + startedBare.Count);
            Check(Arcs(root3).Count == 0 && Children(root3, ImpactName).Count == 0 && Children(root3, PileName).Count == 0
                && LineRendererCount(root3) == LineRendererCount(_root) - 4, "i",
                "a zap without the kit must build no arc, impact, pile or stand-in line");
            Dump.AppendLine("PEST_ZAP_DUMP row=i warning=" + warnings[0]);
            Pass("i", "without the kit two zaps logged one warning ('" + warnings[0] + "'), raised ZapStarted twice, drew and strobed nothing, "
                + "and still held each body at MinScale when its window ended");
        }
        catch (Exception exception)
        {
            Dump.AppendLine("PEST_ZAP_DUMP " + exception.Message);
            throw;
        }
        finally
        {
            File.WriteAllText(dumpPath, Dump.ToString());
            Debug.Log("PEST_ZAP_DUMP file=" + dumpPath);
            foreach (Action unsubscribe in subscriptions) unsubscribe();
            _root = null;
            Object.DestroyImmediate(owned);
            harmony.UnpatchSelf();
            if (s_gcInFrame.Valid) s_gcInFrame.Dispose();
            Cues.Clear();
            _occlusionType = null;
            Time.captureDeltaTime = oldCaptureDelta;
            UnityEngine.Random.state = oldRandom;
            foreach (GameObject listener in oldListeners)
                if (listener != null) listener.SetActive(true);
            if (addedListener) Logger.Listeners.Remove(capture);
            if (addedSource) Logger.Sources.Remove(logSource);
            logField.SetValue(null, savedLog);
            if (savedLog == null) logSource.Dispose();
            capture.Dispose();
            kitProperty.SetValue(null, savedKit);
            warnedField.SetValue(null, savedWarned);
            checkedField.SetValue(null, false);
            if (ownedBundle != null) ownedBundle.Unload(false);
        }
    }
}
