using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Object = UnityEngine.Object;
public static class BlacksiteRappelChecks
{
    private static void Require(bool result, string reason) { if (!result) throw new Exception(reason); }
    public static void Check(AssetBundle bundle)
    {
        Require(bundle != null, "rappel checks require actual ship bundle");
        var prefab = bundle.LoadAllAssets<GameObject>().Single(g => g.name == "BlacksiteShip");
        foreach (float height in new[] { 6f, 18f })
            Passage(prefab, height);
        CableContention();
        Debug.Log("PASS hover: actual hull, cable access and passage routes at 6/18m, obstructed column refused; "
            + "#874 S3 cable ownership: the cache holds the ship FIFO by name, six members wait in ONE order, and the head is admitted the moment it is released");
    }
    private static void Passage(GameObject prefab, float height)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.name = "MoonFloor";
        floor.transform.position = new Vector3(0, -.1f, 0); floor.transform.localScale = new Vector3(120, .2f, 120);
        Physics.SyncTransforms();
        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(floor.transform, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
        var settings = NavMesh.GetSettingsByIndex(0); settings.buildHeightMesh = true;
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(Vector3.zero, new Vector3(125, 10, 125)), Vector3.zero, Quaternion.identity);
        var mesh = NavMesh.AddNavMeshData(data);
        var landing = new Vector3(0, 0, BlacksiteLandingGearPolicy.DropZ);
        var origin = landing - BlacksiteRappelGeometry.CableTopLocal + Vector3.up * height;
        Require(BlacksiteRappelGeometry.TryAccess(origin, Quaternion.identity, ~0, 1.37f, 6, out var access, out var outside, out var why)
            && BlacksiteFlightCorridor.Clear(origin, Quaternion.identity, ~0, null, out access.Altitude, out why), "hover preflight: " + why);
        var ship = Object.Instantiate(prefab, origin, Quaternion.identity); ship.name = "BlacksiteRetrieval_Ship";
        BlacksiteBoardingGeometry.Apply(ship.transform);
        var door = ship.GetComponentsInChildren<Transform>(true).Single(t => t.name == "AnimatedShipDoor");
        var animator = door.GetComponent<Animator>(); animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.SetBool("OpenInOrbit", false); animator.SetBool("Closed", false); animator.Update(4); animator.Update(4);
        Physics.SyncTransforms();
        var deck = BlacksiteShipNavigation.Build(ship.transform, door); var deckMesh = NavMesh.AddNavMeshData(deck);
        var links = BlacksiteShipNavigation.ConnectAccess(ship.transform, landing, landing, access.LadderTopLocal);
        try
        {
            Require(BlacksiteRappelGeometry.TryAccess(origin, Quaternion.identity, ~0, 1.37f, 6,
                out access, out outside, out why, ship.transform), "hover after actual hull: " + why);
            Require(BlacksiteShipNavigation.ValidatePassageRoutes(ship.transform, access, outside, 6, ~0,
                out _, out var ladderWhy, out why) && ladderWhy == null, "hover passage: " + why + " / " + ladderWhy);
            Require(BlacksiteLandingSearchChecks.BuildRoute(ship.transform, outside, outside + Vector3.forward * 10,
                ~0, access.Hover, out _, out why), "hover entrance route: " + why);
            var points = BlacksiteRappelGeometry.Points(origin, Quaternion.identity, access, false);
            var obstruction = GameObject.CreatePrimitive(PrimitiveType.Cube); obstruction.name = "CableObstruction";
            obstruction.transform.position = Vector3.Lerp(points[1], points[2], .5f); obstruction.transform.localScale = new Vector3(2, .5f, 2); Physics.SyncTransforms();
            Require(!BlacksiteRappelGeometry.ValidateColumn(points, ~0, out _), "rappel must reject obstructed cable");
            Object.DestroyImmediate(obstruction);
        }
        finally { foreach (var link in links) if (link.valid) link.Remove(); deckMesh.Remove(); mesh.Remove(); Object.DestroyImmediate(deck); Object.DestroyImmediate(data); }
    }
    // #874 F04 / S3: the cache is the OTHER user of this one rope, and the 2026-09-21 deadlock was
    // an ownership question between it and six bodies rather than a geometry one. The queue is the
    // ship's own shape (plan §3 rule 3): capacity 1, no admission budget, no headway.
    private static void CableContention()
    {
        // The crate is a lane user with a name of its own; production passes its NetworkObjectId.
        const ulong Cache = 9001UL;
        const int Members = 6;
        const float now = 0f;
        var cable = new BlacksitePassageQueue(headwaySeconds: 0f);

        Require(BlacksiteCablePhase.OnCable(BlacksiteCablePhase.Lowering)
                && BlacksiteCablePhase.OnCable(BlacksiteCablePhase.Raising)
                && !BlacksiteCablePhase.OnCable(BlacksiteCablePhase.Ground)
                && !BlacksiteCablePhase.OnCable(BlacksiteCablePhase.Aboard),
            "only a lowering or a raising cache is ON the rope");
        Require(BlacksiteCablePhase.AtCableFoot(BlacksiteCablePhase.Ground)
                && BlacksiteCablePhase.BlocksPersonnel(BlacksiteCablePhase.Ground)
                && BlacksiteCablePhase.BlocksPersonnel(BlacksiteCablePhase.Lowering)
                && !BlacksiteCablePhase.BlocksPersonnel(BlacksiteCablePhase.Aboard),
            "a parked cache blocks a climb without owning the rope, and an aboard cache blocks nothing");
        Require(BlacksiteCablePhase.OwesFootprintClearance(true)
                && !BlacksiteCablePhase.OwesFootprintClearance(false),
            "a lowering owes the touchdown footprint its clearance; a lift, which leaves the ground, does not");

        Require(cable.Request(Cache, now), "the cache is admitted to an empty cable");
        Require(cable.TryGetAdmittedHead(out ulong head) && head == Cache && cable.HasOccupant(now),
            "and the lane names the cache as its holder");
        for (int i = 0; i < Members; i++)
        {
            BlacksiteBrokerVerdict refused = cable.RequestVerdict((ulong)i, now);
            Require(!refused.Admitted && !string.IsNullOrEmpty(refused.Reason),
                "member " + i + " is refused the rope while the cache is on it, with a stated reason");
        }
        Require(cable.OccupantCount == 1 && cable.WaitingCount == Members,
            "six refused members stand in ONE order behind ONE holder: occupants=" + cable.OccupantCount
            + ", waiting=" + cable.WaitingCount);

        // The trip ends and the rope is handed back at once.
        cable.Release(Cache);
        Require(!cable.HasOccupant(now) && cable.OccupantCount == 0,
            "a cache set down on the touchdown holds no cable lane");
        Require(cable.Request(0UL, now), "and the member at the head of the order is admitted at once");
        for (int i = 0; i < Members; i++) cable.Release((ulong)i);
    }
}
