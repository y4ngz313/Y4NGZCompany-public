using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// The DoorSaw group's RealPrefabSurvey row: the saw production chooses for the structure of each real door prefab in
// SurveyDoors, loaded from the installed interior bundles RunNative passes. Each prefab is instantiated alone on the
// fixture's field (no route, no floor, no Stranger), its AnimatedObjectTrigger and InteractTrigger rebound from the UnityPy
// extraction as the bunker row's are, and a DoorLock bridge put on each lock object the extraction's `doorlock` records
// name, with the bundle's doorTrigger, doorTriggerB, twinDoor and canBeLocked; an empty doorTrigger and the cached obstacle
// are filled as DoorLock.Awake fills them. Before the measure every animator of the prefab plays its default state past its
// longest clip, as a spawned door's has long before he reaches it, so the leaf is closed and idle as the game leaves it (a
// Close clip can end off the prefab's own pose: Eternal Void's `2SteelDoorMapModel 2` Door1Close ends with the leaf moved
// and scaled). Production then measures each DoorLock (BundyDoorLeaf.Measure), runs the shape test
// (BundyDoorSawRules.ClassifyLeaf) and the parts check (BundyDoorLeaf.PartsFound), and BundyDoorSawRules.Choose names the
// saw and its reason. His stand point on the NavMesh and the room for his body and for the leaf's flight belong to the
// level a door stands in, not to its prefab, and are taken as met. At each hinge-saw lock the row also measures, across
// the floor, his kick point (production's hinge plan's contact point, where his door emitter stands at the kick) to the
// DoorLock, to the leaf box's centre and to the leaf box (BundyDoorLeaf.LeafBox, the box the loose copy spawns from and
// the landing sound's lookup measures to), and names the widest hinged leaf with its distances.
public static partial class BlacksiteModdedDoorChecks
{
    private const string HingeSaw = "hinge saw", SwingSaw = "swing saw";

    // Each surveyed prefab: its mod's package, the RunNative argument naming its bundle, its root (RunNative extracts the
    // same roots), and the saw each of its DoorLocks must get, in the extraction's order.
    private static readonly (string Mod, string Argument, string Root, string[] Saws)[] SurveyDoors =
    {
        ("Generic_GMD-Generic_Interiors", "-genericBunkerBundlePath", "BunkerHeavyDoorMapModel", new[] { HingeSaw }),
        ("Generic_GMD-Generic_Interiors", "-genericDrSsBundlePath", "Loungedoor", new[] { HingeSaw }),
        ("Generic_GMD-Generic_Interiors", "-genericShBrBundlePath", "Liminaldoor", new[] { HingeSaw }),
        ("Generic_GMD-Generic_Interiors", "-genericShBrBundlePath", "SHBreakroomdoor", new[] { HingeSaw }),
        ("Beaniebe-Liminal_House", "-liminalHouseBundlePath", "HouseDoorNorm", new[] { HingeSaw }),
        ("Beaniebe-Liminal_House", "-liminalHouseBundlePath", "HouseDoorGlass", new[] { HingeSaw }),
        ("Beaniebe-Liminal_House", "-liminalHouseBundlePath", "HouseDoorGlassPool", new[] { HingeSaw }),
        ("Beaniebe-Liminal_House", "-liminalHouseBundlePath", "DoubleDoorOutsideNormalHouse", new[] { SwingSaw }),
        ("LustrousLuna-Eternal_Void", "-eternalVoidBundlePath", "YellowMineDoor", new[] { HingeSaw }),
        ("LustrousLuna-Eternal_Void", "-eternalVoidBundlePath", "2SteelDoorMapModel 2", new[] { HingeSaw }),
        ("Magic_Wesley-WesleysInteriors", "-wesleyDreadLabBundlePath", "SteelDoorMapModelWide", new[] { HingeSaw, HingeSaw }),
        ("Magic_Wesley-WesleysInteriors", "-wesleyDreadLabBundlePath", "JanitorDoorMapModel", new[] { HingeSaw }),
        ("Magic_Wesley-WesleysInteriors", "-wesleyCarnivalBundlePath", "WoodFunhouseDoorSmall", new[] { HingeSaw }),
        ("Magic_Wesley-WesleysInteriors", "-wesleyCarnivalBundlePath", "WoodFunhouseDoorFall", new[] { SwingSaw }),
        ("Magic_Wesley-WesleysInteriors", "-wesleyGrandArmoryBundlePath", "ShippingContainerDoor", new[] { SwingSaw }),
        ("Magic_Wesley-WesleysInteriors", "-wesleyGrandArmoryBundlePath", "NotYellowMineDoor", new[] { HingeSaw }),
    };

    /// <summary>
    /// One line per DoorLock of every <see cref="SurveyDoors"/> prefab, `DoorSaw.RealPrefabSurvey [door] &lt;mod&gt;
    /// &lt;bundle&gt; &lt;prefab&gt;[/&lt;lock object path&gt;]: hinge saw|swing saw (&lt;reason as production's choice line
    /// names it&gt;) [&lt;what production measured&gt;]`, a hinge saw's bracket ending in its kick point's distances
    /// (<see cref="KickReach"/>), then the row's line, which names the widest hinged leaf. PASS when every DoorLock gets
    /// its expected saw; a saw that differs, a DoorLock count that differs or a production throw FAILs it; otherwise a
    /// missing bundle, root or extraction makes that prefab's line and the row UNRESOLVED. A bundle this row loaded is
    /// unloaded once its prefabs are surveyed.
    /// </summary>
    private static Task<string> RealPrefabSurvey(Dictionary<string, AssetBundle> bundles, List<GameObject> owned, int index)
    {
        const string row = "RealPrefabSurvey", ai = "Y4NGZCompany.Escalations.Bundy.AI.";
        Resolved(row);
        Assembly company = doorSaw.Copy.Assembly;
        Type rules = company.GetType(ai + "BundyDoorSawRules"), surveyType = company.GetType(ai + "BundyDoorSawSurvey");
        MethodInfo measure = doorSaw.Leaf != null ? AccessTools.Method(doorSaw.Leaf, "Measure") : null;
        MethodInfo partsFound = doorSaw.Leaf != null ? AccessTools.Method(doorSaw.Leaf, "PartsFound") : null;
        MethodInfo classify = rules != null ? AccessTools.Method(rules, "ClassifyLeaf") : null;
        MethodInfo choose = rules != null ? AccessTools.Method(rules, "Choose") : null;
        MethodInfo verdictText = rules != null ? AccessTools.Method(rules, "LeafVerdictText") : null;
        MethodInfo planHinge = doorSaw.Leaf != null ? AccessTools.Method(doorSaw.Leaf, "PlanHinge") : null;
        MethodInfo leafBox = doorSaw.Leaf != null ? AccessTools.Method(doorSaw.Leaf, "LeafBox") : null;
        Need(row, measure != null && partsFound != null && classify != null && choose != null && verdictText != null && surveyType != null
                && planHinge != null && leafBox != null,
            "production: BundyDoorLeaf.Measure/PartsFound/PlanHinge/LeafBox, BundyDoorSawRules.ClassifyLeaf/Choose/LeafVerdictText or BundyDoorSawSurvey not found");
        Dictionary<string, List<string[]>> lockRecords = DoorLockRecords();
        var failed = new List<string>();
        var unresolved = new List<string>();
        int prefabs = 0, hinge = 0, swing = 0;
        string widest = null;
        float widestWidth = 0f;
        (float Lock, float Centre, float Box) widestReach = default;
        string[] args = Environment.GetCommandLineArgs();
        foreach (var bundle in SurveyDoors.GroupBy(d => d.Argument))
        {
            int at = Array.IndexOf(args, bundle.Key);
            string path = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
            bool loadedBefore = path != null && bundles.ContainsKey(path);
            try
            {
                foreach (var (mod, argument, root, saws) in bundle)
                {
                    string door = Group + "." + row + " [door] " + mod + " " + (path != null ? Path.GetFileName(path) : argument) + " " + root;
                    Scene scene = null;
                    try
                    {
                        scene = Instantiate(row, argument, root, bundles, owned);
                        Activate(scene);
                        foreach (var animator in scene.Instance.GetComponentsInChildren<Animator>())
                            if (animator.runtimeAnimatorController != null)
                                animator.Update(animator.runtimeAnimatorController.animationClips.Where(c => c != null).Select(c => c.length).DefaultIfEmpty(0f).Max() + 1f);
                        Transform top = scene.Instance.transform;
                        List<DoorLock> locks = PlaceDoorLocks(scene, root, lockRecords);
                        prefabs++;
                        if (locks.Count != saws.Length)
                        {
                            Debug.Log(door + ": FAIL " + locks.Count + " DoorLocks in the prefab, expected " + saws.Length);
                            failed.Add(root + " has " + locks.Count + " DoorLocks, expected " + saws.Length);
                            continue;
                        }
                        for (int i = 0; i < locks.Count; i++)
                        {
                            string name = door + (locks.Count > 1 ? "/" + NamesOf(top, locks[i].transform).Substring(root.Length + 1) : "");
                            object[] measured = { locks[i], null };
                            object shape, survey, choice;
                            bool parts;
                            (float Lock, float Centre, float Box)? reach;
                            try
                            {
                                shape = measure.Invoke(null, measured);
                                survey = Activator.CreateInstance(surveyType);
                                Set(survey, "Leaf", classify.Invoke(null, new[] { shape }));
                                Set(survey, "Shape", shape);
                                parts = (bool)partsFound.Invoke(null, new[] { locks[i], measured[1] });
                                Set(survey, "PartsFound", parts);
                                foreach (string met in new[] { "StandOnNavMesh", "BodyRoom", "FlightRoom" }) Set(survey, met, true);
                                choice = choose.Invoke(null, new[] { survey });
                                reach = Get(choice, "Kind").ToString() == "Hinge" ? KickReach(locks[i], measured[1], planHinge, leafBox) : ((float, float, float)?)null;
                            }
                            catch (TargetInvocationException e)
                            {
                                Debug.LogException(e.InnerException);
                                Debug.Log(name + ": FAIL production threw " + e.InnerException.GetType().Name + ": " + e.InnerException.Message);
                                failed.Add(name.Substring(door.Length - root.Length) + " threw " + e.InnerException.GetType().Name);
                                continue;
                            }
                            string reason = Get(choice, "Reason").ToString();
                            string saw = Get(choice, "Kind").ToString() == "Hinge" ? HingeSaw : SwingSaw;
                            string line = name + ": " + saw + " ("
                                + (reason == "LeafNotHinged" ? reason + ": " + verdictText.Invoke(null, new[] { survey }) : reason) + ") ["
                                + Measured(shape, measured[1], parts, top)
                                + (reach.HasValue ? ", kick point " + F(reach.Value.Lock) + " m from the lock, " + F(reach.Value.Centre) + " m from the leaf box's centre, "
                                    + F(reach.Value.Box) + " m from the leaf box" : "") + "]";
                            float width = (float)Get(shape, "LeafWidth");
                            if (reach.HasValue && width > widestWidth)
                            {
                                widest = name.Substring(door.Length - root.Length);
                                widestWidth = width;
                                widestReach = reach.Value;
                            }
                            if (saw == HingeSaw) hinge++; else swing++;
                            if (saw != saws[i])
                            {
                                line += ", expected " + saws[i];
                                failed.Add(name.Substring(door.Length - root.Length) + " " + saw + ", expected " + saws[i]);
                            }
                            Debug.Log(line);
                        }
                    }
                    catch (RowFailure e)
                    {
                        bool open = e.Message.StartsWith("UNRESOLVED ", StringComparison.Ordinal);
                        Debug.Log(door + ": " + (open ? "UNRESOLVED (" + e.Message.Substring("UNRESOLVED ".Length) + ")" : e.Message));
                        (open ? unresolved : failed).Add(root);
                    }
                    finally { Dispose(scene, owned); }
                }
            }
            finally
            {
                if (path != null && !loadedBefore && bundles.TryGetValue(path, out AssetBundle opened))
                {
                    if (opened != null) opened.Unload(true);
                    bundles.Remove(path);
                }
            }
        }
        if (failed.Count > 0)
            throw new RowFailure("FAIL (" + row + ") " + failed.Count + " not as expected: " + string.Join("; ", failed)
                + (unresolved.Count > 0 ? "; UNRESOLVED " + string.Join(", ", unresolved) : ""));
        if (unresolved.Count > 0)
            throw new RowFailure("UNRESOLVED " + unresolved.Count + " of " + SurveyDoors.Length + " prefabs (" + string.Join(", ", unresolved)
                + "), see their [door] lines; the other " + prefabs + " as expected");
        return Task.FromResult("PASS " + (hinge + swing) + " DoorLocks on " + prefabs + " prefabs from " + SurveyDoors.Select(d => d.Argument).Distinct().Count()
            + " bundles, each the expected saw: " + hinge + " hinge saw, " + swing + " swing saw"
            + (widest != null ? "; widest hinged leaf " + widest + " (" + F(widestWidth) + " m), its kick point " + F(widestReach.Lock) + " m from the lock, "
                + F(widestReach.Centre) + " m from the leaf box's centre, " + F(widestReach.Box) + " m from the leaf box" : ""));
    }

    // His kick point at a hinged leaf (the hinge plan's contact point: the hinge line 0.15 m in, at the blade's height,
    // where his door emitter stands at the kick), and its distance across the floor to the DoorLock, to the leaf box's
    // centre and to the leaf box's closest point, clamped in the box's own frame as the landing sound's lookup clamps.
    private static (float Lock, float Centre, float Box) KickReach(DoorLock door, object parts, MethodInfo planHinge, MethodInfo leafBox)
    {
        var leaf = (Transform)Get(parts, "Leaf");
        var kick = (Vector3)Get(planHinge.Invoke(null, new[] { parts, leaf.position }), "Contact");
        object[] box = { parts, 0f, null, null, null };
        leafBox.Invoke(null, box);
        var centre = (Vector3)box[2];
        var half = (Vector3)box[3];
        var orientation = (Quaternion)box[4];
        Vector3 local = Quaternion.Inverse(orientation) * (kick - centre);
        Vector3 closest = centre + orientation * Vector3.Min(Vector3.Max(local, -half), half);
        return (Horizontal(kick, door.transform.position), Horizontal(kick, centre), Horizontal(kick, closest));
    }

    // The extraction's doorlock records per root: path, ordinal, names, canBeLocked, doorTrigger, doorTriggerB, twinDoor.
    private static Dictionary<string, List<string[]>> DoorLockRecords()
    {
        var records = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-moddedDoorControls");
        string path = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return records;
        List<string[]> current = null;
        foreach (string line in File.ReadAllLines(path))
        {
            var cells = line.Split('\t');
            if (cells[0] == "root") records[Unescape(cells[1])] = current = new List<string[]>();
            else if (cells[0] == "doorlock" && current != null) current.Add(cells);
        }
        return records;
    }

    /// <summary>
    /// A DoorLock bridge on each lock object the extraction names under the root, in its order, with the bundle's door
    /// fields; an empty doorTrigger is the lock object's InteractTrigger and the cached obstacle its NavMeshObstacle, as
    /// DoorLock.Awake sets them (its lifecycle does not run here). A record or reference the loaded prefab does not match
    /// is the prefab's UNRESOLVED line.
    /// </summary>
    private static List<DoorLock> PlaceDoorLocks(Scene scene, string root, Dictionary<string, List<string[]>> lockRecords)
    {
        Transform top = scene.Instance.transform;
        List<string[]> records = lockRecords.TryGetValue(root, out var found) ? found : new List<string[]>();
        var locks = new List<DoorLock>();
        foreach (string[] record in records)
        {
            Transform node = AtPath(top, record[1]);
            if (node == null || NamesOf(top, node) != Unescape(record[3]))
                throw new RowFailure("UNRESOLVED the extraction's DoorLock " + Unescape(record[3]) + " is not at " + record[1] + " in the loaded " + root);
            locks.Add(node.gameObject.AddComponent<FixtureDoor>());
        }
        T Reference<T>(string reference, string field) where T : Component
        {
            if (reference == "-") return null;
            string[] cells = reference.Split('|');
            Transform node = cells.Length == 3 && cells[1] == typeof(T).Name ? AtPath(top, cells[0]) : null;
            T target = node != null ? node.GetComponents<T>().ElementAtOrDefault(int.Parse(cells[2], CultureInfo.InvariantCulture)) : null;
            if (target == null) throw new RowFailure("UNRESOLVED " + root + "'s DoorLock." + field + " " + reference + " does not resolve on the loaded prefab");
            return target;
        }
        for (int i = 0; i < locks.Count; i++)
        {
            string[] record = records[i];
            DoorLock door = locks[i];
            InteractTrigger trigger = Reference<InteractTrigger>(record[5], "doorTrigger");
            door.canBeLocked = record[4] == "1";
            door.doorTrigger = trigger != null ? trigger : door.GetComponent<InteractTrigger>();
            door.doorTriggerB = Reference<InteractTrigger>(record[6], "doorTriggerB");
            door.twinDoor = Reference<DoorLock>(record[7], "twinDoor");
            AccessTools.Field(typeof(DoorLock), "navMeshObstacle").SetValue(door, door.GetComponent<NavMeshObstacle>());
        }
        return locks;
    }

    // What production measured for one DoorLock: its door fields and lock object (what is set or missing), its clips, open
    // poses and moving roots, the one mover's turn, hinge tilt and slide, the leaf it found with its pivot against the
    // leaf's width faces, and whether the release's parts were found.
    private static string Measured(object shape, object parts, bool partsFound, Transform top)
    {
        var notes = new List<string>();
        foreach (var (field, note) in new[] { ("HasTwinDoor", "twinDoor"), ("HasDoorTriggerB", "doorTriggerB"), ("HasSecondAnimator", "triggerAnimatorB") })
            if ((bool)Get(shape, field)) notes.Add(note + " set");
        foreach (var (field, note) in new[] { ("HasDoorTrigger", "no doorTrigger"), ("LockHasSolid", "no solid on the lock object"),
            ("LockHasInteractTrigger", "no InteractTrigger on the lock object"), ("LockHasObstacle", "no NavMeshObstacle on the lock object") })
            if (!(bool)Get(shape, field)) notes.Add(note);
        notes.Add(Get(shape, "LeafClipCount") + " clips, " + Get(shape, "OpenPoseCount") + " open poses, " + Get(shape, "MoverCount") + " moving roots");
        if ((int)Get(shape, "MoverCount") == 1)
            notes.Add("lock " + ((bool)Get(shape, "LockOnLeaf") ? "on" : "off") + " the leaf, turns " + F((float)Get(shape, "RotationDegrees")) + " deg about an axis "
                + F((float)Get(shape, "AxisTiltDegrees")) + " deg off vertical, moves " + F((float)Get(shape, "TranslationMetres")) + " m");
        var leaf = (Transform)Get(parts, "Leaf");
        if (leaf != null)
            notes.Add("leaf " + NamesOf(top, leaf) + ", pivot " + F((float)Get(shape, "PivotToWidthFace")) + " m from the nearer width face, width "
                + F((float)Get(shape, "LeafWidth")) + " m" + ((bool)Get(shape, "HingeThroughThickness") ? "" : ", outside the thickness"));
        notes.Add("parts " + (partsFound ? "found" : "missing"));
        return string.Join(", ", notes);
    }
}
