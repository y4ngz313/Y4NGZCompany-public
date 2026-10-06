using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Object = UnityEngine.Object;

// Actual player-loop carving, after preflight accepted the route. A baked obstacle box
// can leave walkable ground beneath its top and is not an adequate substitute.
public static class BlacksiteTouchdownChecks
{
    private const string Pending = "BlacksiteTouchdownChecks.Pending";
    private static GameObject ship, floor;
    private static AssetBundle bundle;
    private static NavMeshData data;
    private static NavMeshDataInstance mesh;
    private static int startedFrame;
    private static double deadline;
    private static Vector3 origin;
    private static Quaternion rotation;
    private static bool blockedStarboard = true, preflightAccepted;
    private static int selectedLadder;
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
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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
            GameObject prefab = null;
            foreach (var item in bundle.LoadAllAssets<GameObject>()) if (item.name == "BlacksiteShip") prefab = item;
            if (!BlacksiteLandingGeometry.ConfigureShip(prefab.transform, out var versionWhy)) throw new Exception(versionWhy);
            floor = new GameObject("MoonGround"); floor.transform.position = new Vector3(0, -.1f, 0);
            floor.AddComponent<BoxCollider>().size = new Vector3(100, .2f, 100);
            rotation = Quaternion.Euler(0, 292, 0);
            var settings = NavMesh.GetSettingsByIndex(0);
            var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource {
                shape = NavMeshBuildSourceShape.Box, size = new Vector3(100, .2f, 100),
                transform = floor.transform.localToWorldMatrix, area = 0 } };
            if (blockedStarboard)
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox,
                    size = new Vector3(2f, 4f, 2f), area = 1,
                    transform = Matrix4x4.TRS(rotation * new Vector3(7.2f, 0, -4.73f), rotation, Vector3.one) });
            data = NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(Vector3.zero, new Vector3(100, 12, 100)), Vector3.zero, Quaternion.identity);
            mesh = NavMesh.AddNavMeshData(data); Physics.SyncTransforms();
            rotation = Quaternion.Euler(0, 292, 0);
            if (!BlacksiteLandingGeometry.TrySupport(Vector3.zero, rotation, ~0, BlacksiteLandingGearPolicy.DefaultFootToDeck, out origin, out var why))
                throw new Exception("Support failed: " + why);
            preflightAccepted = BlacksiteBoardingGeometry.TryAccess(origin, rotation, ~0, BlacksiteLandingGearPolicy.DefaultFootToDeck, out var before, out _, out why);
            selectedLadder = before.LadderIndex;
            Debug.Log("touchdown before carve: starboardHole=" + blockedStarboard + " accepted=" + preflightAccepted + " ladder=" + before.LadderSide + " mount=" + before.LadderMountLocal + " agentRadius=" + settings.agentRadius);
            ship = Object.Instantiate(prefab, origin, rotation); ship.name = "BlacksiteRetrieval_Ship"; BlacksiteBoardingGeometry.Apply(ship.transform);
            foreach (var spec in BlacksiteHullBlockers.Specs(ship.transform, null))
            {
                var go = new GameObject("Carve_" + spec.Label); go.transform.SetParent(ship.transform, false); go.transform.localPosition = spec.Center;
                var obstacle = go.AddComponent<NavMeshObstacle>(); obstacle.shape = NavMeshObstacleShape.Box;
                BlacksiteHullBlockers.ConfigureGroundObstacle(ship.transform, obstacle, spec); obstacle.carving = true; obstacle.carveOnlyStationary = false;
            }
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
            bool okay = BlacksiteBoardingGeometry.TryAccess(origin, rotation, ~0, BlacksiteLandingGearPolicy.DefaultFootToDeck, out var after, out _, out var why, ship.transform);
            for (int i = 0; i < 2; i++)
            {
                bool foot = BlacksiteBoardingGeometry.TryLadderFoot(origin, rotation, i, ~0, BlacksiteLandingGearPolicy.DefaultFootToDeck, ship.transform, out var mount, out var reason);
                Debug.Log("touchdown after carve: " + BlacksiteLandingGearPolicy.Ladders[i].Side + " valid=" + foot + " mount=" + mount + " reason=" + reason);
            }
            if (blockedStarboard)
            {
                if (preflightAccepted || okay) throw new Exception("Preflight must reject a site whose only uncarved foot is inside the future hull carve; before=" + preflightAccepted + " after=" + okay + " reason=" + why);
                Clear(); blockedStarboard = false; Begin(); return;
            }
            if (!preflightAccepted || !okay || after.LadderIndex != selectedLadder)
                throw new Exception("Accepted preflight loses its selected ladder after live hull carve: " + why);
            File.WriteAllText(Path.Combine(Application.dataPath, "../touchdown-results.txt"), "PASS live player-loop hull carving: unusable port-only site rejected before flight; valid starboard route retained after touchdown at 3m deck height, yaw 292.");
            Finish(null);
        }
        catch (Exception e) { Finish(e); }
    }
    private static void Finish(Exception error)
    {
        EditorApplication.update -= Observe;
        Clear();
        if (error != null) Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
    private static void Clear()
    {
        if (ship != null) Object.DestroyImmediate(ship);
        if (floor != null) Object.DestroyImmediate(floor);
        if (mesh.valid) mesh.Remove();
        if (data != null) Object.DestroyImmediate(data);
        if (bundle != null) bundle.Unload(true);
        ship = floor = null; bundle = null; data = null;
    }
}
