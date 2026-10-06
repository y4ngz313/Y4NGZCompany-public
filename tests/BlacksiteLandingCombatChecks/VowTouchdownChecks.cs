using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Object = UnityEngine.Object;

// #1305: touchdown of the sealed landing plan on a cached moon. The search's plan is published as
// SealAccessServer publishes it - pose, access, exit, egress and retained route, no re-derived
// access - under the real hull: a ground hull's carving runs through the player loop first, a hover
// hull carves nothing. A ground plan's ladder leg (TryLadderLeg, the leg the search's deck proof walks) must
// pass on the real hull, the retained route must re-prove out and back and be walked both ways, and six members are
// released one after another: ground onto bound deck slots, hover from a deck slot down the rope link
// to the plan's foot and on to their own egress slot.
// No extracted game assets are committed or packaged.
public static class BlacksiteVowTouchdownChecks
{
    private const string Pending = "BlacksiteVowTouchdownChecks.Pending";
    private const int Mask = 2305, Members = 6;
    private static GameObject ship, prefab;
    private static Transform surface;
    private static BlacksiteLandingSearch search;
    private static BlacksiteLandingPlan plan;
    private static BlacksiteEntranceApproach approach;
    private static AssetBundle bundle;
    private static NavMeshData data;
    private static NavMeshDataInstance mesh;
    private static int startedFrame;
    private static double deadline;
    private static Vector3 origin, mainEntrance;
    private static Quaternion rotation;
    private static bool hovering;
    private static string Moon { get { var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-blacksiteMoon"); return index < 0 ? "Level3Vow" : args[index + 1]; } }
    private static float FootToDeck => BlacksiteLandingGearPolicy.DefaultFootToDeck;
    private static NavMeshData deckData;
    private static NavMeshDataInstance deckMesh;
    private static List<NavMeshLinkInstance> links = new List<NavMeshLinkInstance>();
    [InitializeOnLoadMethod]
    private static void Resume()
    {
        EditorApplication.playModeStateChanged -= Changed;
        EditorApplication.playModeStateChanged += Changed;
    }
    public static void Run()
    {
        if (!EditorApplication.isPlaying)
        {
            SessionState.SetBool(Pending, true);
            EditorSceneManager.OpenScene("Assets/Moons/" + Moon + ".unity");
            EditorApplication.EnterPlaymode(); return;
        }
        Begin();
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false); Begin();
    }
    private static void Begin()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            bundle = AssetBundle.LoadFromFile(args[Array.IndexOf(args, "-blacksiteBundlePath") + 1]);
            if (bundle == null) throw new Exception("Missing ship bundle");
            prefab = null;
            foreach (var item in bundle.LoadAllAssets<GameObject>()) if (item.name == "BlacksiteShip") prefab = item;
            if (!BlacksiteLandingGeometry.ConfigureShip(prefab.transform, out var versionWhy)) throw new Exception(versionWhy);
            string guid = File.ReadAllText(Path.Combine(Application.dataPath, "Moons/" + Moon + ".navguid"));
            data = AssetDatabase.LoadAssetAtPath<NavMeshData>(AssetDatabase.GUIDToAssetPath(guid));
            surface = null;
            foreach (var t in Object.FindObjectsOfType<Transform>()) if (t.name == "FixtureNavSurface") surface = t;
            mesh = NavMesh.AddNavMeshData(data, surface.position, surface.rotation);
            Physics.SyncTransforms();
            var all = Object.FindObjectsOfType<Transform>();
            BlacksiteLandingSearchChecks.RegisterLadders(all);
            var main = mainEntrance = all.Single(t => t.name == "FixtureMainEntrance").position;
            var outsideNodes = all.Where(t => t.name.StartsWith("FixtureOutsideNode")).Select(t => t.position).ToArray();
            // #874 plan B: the landing job's one entrance approach, resolved as the runtime resolves it.
            approach = BlacksiteLandingGeometry.ResolveEntranceApproach(main, Mask, () => BlacksiteLandingGeometry.OutsideReach(outsideNodes, main, Mask));
            search = new BlacksiteLandingSearch(approach, new Vector3(1.27f, .28f, -7.5f), outsideNodes, Mask, FootToDeck, Members);
            EditorApplication.update += SearchStep; return;
        }
        catch (Exception e) { Finish(e); }
    }
    private static void SearchStep()
    {
        try
        {
            search.Advance();
            if (!search.Complete) return;
            EditorApplication.update -= SearchStep;
            PlaceShip();
        }
        catch (Exception e) { EditorApplication.update -= SearchStep; Finish(e); }
    }
    private static void PlaceShip()
    {
        try
        {
            Debug.Log("ASYNC SEARCH " + Moon + " " + search.Summary);
            if (!search.Found) throw new Exception(Moon + " landing search sealed no plan: " + search.FailureReason);
            plan = search.Plan; origin = plan.Origin; rotation = plan.Rotation; hovering = plan.Hover;
            var settings = NavMesh.GetSettingsByIndex(0);
            Debug.Log("Touchdown " + Moon + " plan=" + (hovering ? "hover" : "ground") + " yaw=" + rotation.eulerAngles.y.ToString("F4") + " origin=" + origin
                + " foot=" + plan.Foot + " exit=" + plan.Exit + " ladder=" + plan.Access.LadderSide + " agentRadius=" + settings.agentRadius);
            for (int i = 0; !hovering && i < 2; i++)
            {
                bool valid = BlacksiteBoardingGeometry.TryLadderFoot(origin, rotation, i, Mask, FootToDeck, null, out var foot, out var reason);
                Debug.Log("Touchdown before carve foot=" + foot + " valid=" + valid + " reason=" + reason);
            }
            ship = Object.Instantiate(prefab, origin, rotation); ship.name = "BlacksiteRetrieval_Ship";
            BlacksiteBoardingGeometry.Apply(ship.transform);
            Physics.SyncTransforms();
            Transform closet = null;
            foreach (var t in ship.GetComponentsInChildren<Transform>(true)) if (t.name == "StorageCloset") closet = t;
            foreach (var spec in hovering ? new List<BlacksiteHullBlockerSpec>() : BlacksiteHullBlockers.Specs(ship.transform, closet))
            {
                var go = new GameObject("Carve_" + spec.Label); go.transform.SetParent(ship.transform, false); go.transform.localPosition = spec.Center;
                var obstacle = go.AddComponent<NavMeshObstacle>(); obstacle.shape = NavMeshObstacleShape.Box;
                BlacksiteHullBlockers.ConfigureGroundObstacle(ship.transform, obstacle, spec); obstacle.carving = true; obstacle.carveOnlyStationary = false;
            }
            Transform door = null;
            foreach (var t in ship.GetComponentsInChildren<Transform>(true)) if (t.name == "AnimatedShipDoor") door = t;
            deckData = BlacksiteShipNavigation.Build(ship.transform, door); deckMesh = NavMesh.AddNavMeshData(deckData);
            links = BlacksiteShipNavigation.ConnectAccess(ship.transform, ship.transform.TransformPoint(plan.Access.DropLandingLocal),
                ship.transform.TransformPoint(plan.Access.LadderMountLocal), plan.Access.LadderTopLocal);
            var animator = door.GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.SetBool("OpenInOrbit", false); animator.SetBool("Closed", false);
            animator.Update(4f); animator.Update(4f);
            Physics.SyncTransforms(); startedFrame = Time.frameCount; deadline = EditorApplication.timeSinceStartup + 15;
            EditorApplication.update += Observe;
        }
        catch (Exception e) { Finish(e); }
    }
    private static void Observe()
    {
        if (Time.frameCount - startedFrame < 12 && EditorApplication.timeSinceStartup < deadline) return;
        EditorApplication.update -= Observe;
        try
        {
            if (Time.frameCount - startedFrame < 12) throw new Exception("Carving player loop did not advance");
            for (int i = 0; !hovering && i < 2; i++)
            {
                bool foot = BlacksiteBoardingGeometry.TryLadderFoot(origin, rotation, i, Mask, FootToDeck, ship.transform, out var mount, out var reason);
                Debug.Log("touchdown after carve: " + BlacksiteLandingGearPolicy.Ladders[i].Side + " valid=" + foot + " mount=" + mount + " reason=" + reason);
            }
            // Every leg is asked and every refusal reported, so one moon's run names all of them.
            var failures = new List<string>();
            // A ground plan's ladder top to the door on the real hull, through the search's own leg helper.
            string legWhy = "none";
            bool leg = hovering || BlacksiteShipNavigation.TryLadderLeg(ship.transform, plan.Access, Mask, out legWhy);
            Debug.Log("TOUCHDOWN PROOF " + Moon + " ladderLeg=" + (hovering ? "none" : leg ? "ok" : "fail") + " reason=" + legWhy);
            if (!leg) failures.Add("the sealed ground plan's ladder leg fails on the hull: " + legWhy);
            var physicalMount = ship.transform.TransformPoint(plan.Access.LadderMountLocal);
            if (!BlacksiteLandingGeometry.Ground(physicalMount, .6f, Mask, null, out var supported)
                || Mathf.Abs(physicalMount.y - supported.point.y) > .01f)
                failures.Add("ladder mount must stay on the physical floor, not the navigation approximation");
            if (!BlacksiteLandingJudgeChecks.ProveRetainedRoute(plan, approach, Mask, out var retainedWhy))
                failures.Add("the plan's retained route is not walkable at touchdown: " + retainedWhy);
            else Debug.Log("PASS " + Moon + " retained entrance corridor: native waypoint paths remain physically walkable outbound and inbound.");
            try { if (hovering) VerifyRopeReleases(); else VerifyDeploymentSlots(); }
            catch (Exception release) { failures.Add(release.Message); }
            if (failures.Count > 0) throw new Exception(Moon + " touchdown: " + string.Join(" | ", failures));
            File.WriteAllText(Path.Combine(Application.dataPath, "../" + Moon + "-touchdown-results.txt"),
                "PASS " + Moon + " sealed " + (hovering ? "hover" : "ground") + " plan at touchdown: original navigation, actual hull, open door, the ground ladder leg on the hull, retained approach/return including world ladders, deck links and six sequential releases.");
            Finish(null);
        }
        catch (Exception e) { Finish(e); }
    }
    private static void VerifyDeploymentSlots()
    {
        var actors = new List<GameObject>();
        var occupied = new List<Vector3>();
        Vector3 doorApproach = ship.transform.Find("DoorApproach").position;
        try
        {
            for (int i = 0; i < Members; i++)
            {
                var actor = new GameObject("TouchdownRaider" + i); actors.Add(actor);
                Vector3 desired = ship.transform.TransformPoint(new Vector3(i % 2 == 0 ? -.65f : .65f, .1f, 5.3f - i / 2 * 1.35f));
                if (!BlacksiteShipNavigation.TryDeploymentSlot(ship.transform, actor.transform, desired, doorApproach, occupied, Mask, out var slot))
                    throw new Exception(Moon + " deployment slot failed for member " + i);
                actor.SetActive(false);
                var nativeAgent = actor.AddComponent<NavMeshAgent>(); nativeAgent.enabled = false;
                nativeAgent.areaMask = NavMesh.AllAreas & ~BlacksiteShipNavigation.DeckAreaMask;
                // Match the failure: native creation may already have selected moon ground.
                actor.transform.position = slot - Vector3.up * FootToDeck; actor.SetActive(true);
                if (!BlacksiteShipNavigation.TryBindDeploymentAgent(nativeAgent, slot, Mask)
                    || Mathf.Abs(actor.transform.position.y - slot.y) > .15f
                    || (nativeAgent.areaMask & BlacksiteShipNavigation.DeckAreaMask) == 0)
                    throw new Exception("Native activation lost the validated deck slot for member " + i);
                nativeAgent.enabled = false;
                occupied.Add(slot);
            }
            Debug.Log("PASS " + Moon + " six deck deployment slots bound at heading " + rotation.eulerAngles.y.ToString("F2"));
        }
        finally { foreach (var actor in actors) Object.DestroyImmediate(actor); }
    }
    // Six members, one after another: a deck slot behind the ones already taken, a complete
    // navigation path from it down the rope link to the plan's foot, and a walk from the foot to the
    // member's own egress slot.
    private static void VerifyRopeReleases()
    {
        var actors = new List<GameObject>();
        var occupied = new List<Vector3>();
        Vector3 doorApproach = ship.transform.Find("DoorApproach").position;
        if (!NavMesh.SamplePosition(plan.Foot, out var foot, .6f, ~BlacksiteShipNavigation.DeckAreaMask))
            throw new Exception(Moon + " the plan's rope foot " + plan.Foot.ToString("F2") + " has no outside navigation");
        try
        {
            for (int i = 0; i < Members; i++)
            {
                var actor = new GameObject("TouchdownRappeller" + i); actors.Add(actor);
                Vector3 desired = ship.transform.TransformPoint(new Vector3(i % 2 == 0 ? -.65f : .65f, .1f, 5.3f - i / 2 * 1.35f));
                if (!BlacksiteShipNavigation.TryDeploymentSlot(ship.transform, actor.transform, desired, doorApproach, occupied, Mask, out var slot))
                    throw new Exception(Moon + " hover deployment slot failed for member " + i);
                var path = new NavMeshPath();
                if (!NavMesh.SamplePosition(slot, out var deck, .4f, BlacksiteShipNavigation.DeckAreaMask)
                    || !NavMesh.CalculatePath(deck.position, foot.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                    throw new Exception(Moon + " member " + i + " has no complete path from deck slot " + slot.ToString("F2") + " down the rope link to the foot "
                        + plan.Foot.ToString("F2") + ": status=" + path.status);
                if (!BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, plan.Foot, plan.Egress[i], Mask, out _, out var walkWhy))
                    throw new Exception(Moon + " member " + i + " cannot walk from the rope foot to egress slot " + plan.Egress[i].ToString("F2") + ": " + walkWhy);
                occupied.Add(slot);
            }
            Debug.Log("PASS " + Moon + " six rope releases: deck slot, rope link to the foot, foot to egress slot, at heading " + rotation.eulerAngles.y.ToString("F2"));
        }
        finally { foreach (var actor in actors) Object.DestroyImmediate(actor); }
    }
    private static void Finish(Exception error)
    {
        EditorApplication.update -= Observe; EditorApplication.update -= SearchStep;
        Clear();
        if (error != null) Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
    private static void Clear()
    {
        foreach (var link in links) if (link.valid) link.Remove(); links.Clear();
        if (deckMesh.valid) deckMesh.Remove();
        if (deckData != null) Object.DestroyImmediate(deckData);
        if (ship != null) Object.DestroyImmediate(ship);
        if (mesh.valid) mesh.Remove();

        if (bundle != null) bundle.Unload(true);
        ship = null; bundle = null; data = null;
    }
}
