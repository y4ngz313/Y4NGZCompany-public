using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Object = UnityEngine.Object;
// #874 S1.3: the deployed cargo container is placed into the whole landing layout. The recorded
// March/Payload pose (yaw 298.9, tilt 5.1) is reproduced on synthetic sloped ground because the
// March scene is not among the extracted moons; the ship bundle and the crate prefab are real.
public static class BlacksiteCargoChecks
{
    private static int checks;
    public static int Checks => checks;
    private static readonly List<Object> Cleanup = new List<Object>();
    private const float FootToDeck = BlacksiteLandingGearPolicy.DefaultFootToDeck;
    // The recorded March touchdown: ship yaw and the fitted gear tilt, and the facility entrance
    // offset from the ship (evidence: blacksite-filtered.log lines 3875 and the access validation).
    private const float MarchYaw = 298.9f, MarchTilt = 5.1f;
    private static readonly Vector3 MarchEntranceOffset = new Vector3(-24f, 0f, 33f);
    private static void Check(bool okay, string name) { checks++; if (!okay) throw new Exception(name); }
    private static GameObject Box(string name, Vector3 pos, Vector3 size)
    { var go = new GameObject(name); go.transform.position = pos; go.AddComponent<BoxCollider>().size = size; Cleanup.Add(go); return go; }
    private static void Clear() { foreach (var obj in Cleanup) if (obj != null) Object.DestroyImmediate(obj); Cleanup.Clear(); Physics.SyncTransforms(); }
    private static NavMeshDataInstance FloorNavigation(Quaternion groundRotation, (Vector3 origin, Quaternion rotation)? hull = null)
    {
        var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
            size = new Vector3(220, .2f, 220), transform = Matrix4x4.TRS(new Vector3(0, -.1f, 0), groundRotation, Vector3.one), area = 0 } };
        if (hull.HasValue) foreach (var spec in BlacksiteHullBlockers.Fixed)
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, size = spec.Size,
                transform = Matrix4x4.TRS(hull.Value.origin + hull.Value.rotation * spec.Center, hull.Value.rotation, Vector3.one), area = 1 });
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(Vector3.zero, new Vector3(240, 40, 240)), Vector3.zero, Quaternion.identity);
        Cleanup.Add(data); return NavMesh.AddNavMeshData(data);
    }

    private static GameObject LoadCrate()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-blacksiteContractsBundlePath");
        Check(index >= 0 && index + 1 < args.Length, "the contracts bundle path is supplied to the cargo checks");
        foreach (var loaded in AssetBundle.GetAllLoadedAssetBundles())
        { var existing = loaded.LoadAsset<GameObject>("BlacksiteCargoCrate"); if (existing != null) return existing; }
        var bundle = AssetBundle.LoadFromFile(args[index + 1]);
        Check(bundle != null, "lgucontracts.bundle loads in the fixture");
        var prefab = bundle.LoadAsset<GameObject>("BlacksiteCargoCrate");
        Check(prefab != null, "lgucontracts.bundle carries BlacksiteCargoCrate");
        return prefab;
    }

    public static void Run(GameObject shipPrefab)
    {
        var crate = LoadCrate();
        Check(BlacksiteCargoLayout.TryFootprint(crate, out var footCenter, out var footHalf), "the crate footprint is measured from the shipped prefab's own colliders");
        Debug.Log($"crate footprint from the bundle: center={footCenter.ToString("F3")} half={footHalf.ToString("F3")} size={(footHalf * 2f).ToString("F3")} diagonal={BlacksiteCargoLayout.Diagonal(footHalf):F3}");

        // The recorded pose is roll-dominant (world euler 357.8, 298.9, 4.5). Tilting the ground
        // about the ship's own forward axis puts the recorded bank on the gear as pure roll, which
        // is what the March landing settled into.
        var ground = Box("MarchGround", new Vector3(0, -.1f, 0), new Vector3(220, .2f, 220));
        var yaw = Quaternion.Euler(0, MarchYaw, 0);
        var groundRotation = Quaternion.AngleAxis(MarchTilt, yaw * Vector3.forward);
        var rotation = groundRotation * yaw;
        ground.transform.rotation = groundRotation; Physics.SyncTransforms();
        Check(BlacksiteLandingGeometry.TrySupport(Vector3.zero, rotation, ~0, FootToDeck, out var origin, out var supportWhy),
            "the recorded March pose is supported: " + supportWhy);
        float tilt = Vector3.Angle(Vector3.up, rotation * Vector3.up);
        Check(Mathf.Abs(tilt - MarchTilt) < .05f, "the fixture reproduces the recorded 5.1-degree gear tilt: " + tilt);
        var nav = FloorNavigation(groundRotation, (origin, rotation));
        Check(BlacksiteBoardingGeometry.TryAccess(origin, rotation, ~0, FootToDeck, out var access, out var exit, out var accessWhy), "March-pose access: " + accessWhy);
        var ship = Object.Instantiate(shipPrefab); Cleanup.Add(ship);
        ship.transform.SetPositionAndRotation(origin, rotation); BlacksiteBoardingGeometry.Apply(ship.transform); Physics.SyncTransforms();
        Check(BlacksiteBoardingGeometry.TryAccess(origin, rotation, ~0, FootToDeck, out access, out exit, out accessWhy, ship.transform), "landed March-pose access: " + accessWhy);
        Vector3 rendezvous = exit, entrance = origin + MarchEntranceOffset;
        Check(BlacksiteLandingGeometry.Ground(entrance, 3f, ~0, null, out var entranceFloor), "the synthetic facility entrance stands on ground");
        entrance = entranceFloor.point;
        Check(BlacksiteLandingSearchChecks.BuildRoute(ship.transform, exit, entrance, ~0, false, out var groundRoute, out var routeWhy), "the outgoing ground route to the entrance builds: " + routeWhy);
        Vector3 cartStaging = ship.transform.TransformPoint(access.DropLandingLocal) + ship.transform.forward * 4f;

        var lanes = BlacksiteCargoLayout.Reserve(ship.transform, access, rendezvous, exit, groundRoute, cartStaging, entrance);

        // The defect: the old sampler's ring band (2.5-4.5 m) lands the measured crate inside the
        // reserved lanes. The layout must not choose such a site.
        Check(BlacksiteCargoLayout.TrySite(ship.transform, rotation, rendezvous, lanes, footCenter, footHalf, ~0, 0, out var site, out var sacrificed, out var siteWhy),
            "a clear March-pose cargo site exists on the first strict attempt: " + siteWhy);
        Debug.Log($"March cargo site: {site.ToString("F2")} shipLocal={ship.transform.InverseTransformPoint(site).ToString("F2")} rendezvousDistance={Vector3.Distance(site, rendezvous):F2}");
        AssertClear(ship.transform, rotation, lanes, site, footCenter, footHalf, 4);

        // With the real crate spawned at that site every lane the site rule kept it out of is still
        // walkable, and the crate is physically present: the same colliders that blocked member 3's
        // passage in the review. #874 Q5: the production re-proof with the crate present is gone -
        // the site rule is the proof - so the fixture walks the lanes itself.
        var spawned = Object.Instantiate(crate); Cleanup.Add(spawned);
        spawned.transform.SetPositionAndRotation(site, rotation); Physics.SyncTransforms();
        Vector3 loading = site + rotation * Vector3.back * BlacksiteCargoLayout.LoadingReach;
        Check(BlacksiteLandingGeometry.TryFloorNav(loading, ~0, out loading, .6f), "the loading approach has navigable floor");
        AssertLanesWalkable(lanes, spawned.transform, "the ground site");
        Check(BlacksiteCargoLayout.CountApproaches(site, rotation, footHalf, ~0) >= BlacksiteCargoLayout.MinAccessApproaches,
            "players keep open approaches around the deployed container");
        // The crate itself is solid: a probe standing in it is refused, so the lane walk above is
        // not passing because the crate has no collision.
        Check(!BlacksitePhysicalStep.CanOccupy(BlacksitePhysicalStep.ProbeTransform, site, ~0, out var crateBlocker) && crateBlocker != null
            && (crateBlocker.transform == spawned.transform || crateBlocker.transform.IsChildOf(spawned.transform)),
            "the deployed crate is a solid obstacle to a soldier capsule");
        Check(BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, rendezvous, loading, ~0, out _, out var loadWhy),
            "the loading position stays reachable with the container present: " + loadWhy);

        SixActors(ship, access, exit, rotation);
        Object.DestroyImmediate(spawned); Cleanup.Remove(spawned); Physics.SyncTransforms();

        NarrowSite(ship, access, rendezvous, exit, groundRoute, cartStaging, entrance, rotation, footCenter, footHalf);
        Blocked(ship, access, rendezvous, exit, groundRoute, cartStaging, entrance, rotation, footCenter, footHalf);
        nav.Remove(); Clear();
        Hover(shipPrefab, crate, footCenter, footHalf);
        Debug.Log("PASS Blacksite cargo layout checks: " + checks);
    }

    private static void AssertClear(Transform ship, Quaternion rotation, List<BlacksiteCargoLane> lanes, Vector3 site, Vector3 footCenter, Vector3 footHalf, int sacrificedFrom)
    {
        Vector3 center = site + rotation * footCenter, reserved = BlacksiteCargoLayout.Reserved(footHalf);
        foreach (var lane in lanes)
        {
            if (lane.Tier >= sacrificedFrom) continue;
            Check(!BlacksiteCargoLayout.Intrudes(lane, center, rotation, reserved), "the chosen crate site clears " + lane.Label + ": site=" + site.ToString("F2"));
        }
        Check(!BlacksiteHullBlockers.InsideGroundFootprint(ship.position, ship.rotation, site, BlacksiteCargoLayout.Diagonal(footHalf)),
            "the chosen crate site clears the carved hull footprint");
    }
    // #874 Q5: the fixture's own physical walk of a lane set with the real crate standing in it.
    // A lane sample is only the crate's fault when the crate is the blocker; each sample is
    // grounded first, so a lane crossing terrain relief is not read as an obstruction.
    private static void AssertLanesWalkable(List<BlacksiteCargoLane> lanes, Transform crate, string what)
    {
        foreach (var lane in lanes)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(lane.A, lane.B) / .35f), 1, 160);
            for (int i = 0; i <= steps; i++)
            {
                Vector3 point = Vector3.Lerp(lane.A, lane.B, i / (float)steps);
                if (!BlacksiteLandingGeometry.Ground(point, .8f, ~0, null, out var floor)) continue;
                if (BlacksitePhysicalStep.CanOccupy(BlacksitePhysicalStep.ProbeTransform, floor.point, ~0, out var blocker)) continue;
                Check(blocker == null || (blocker.transform != crate && !blocker.transform.IsChildOf(crate)),
                    what + ": the real crate leaves " + lane.Label + " walkable at " + floor.point.ToString("F2"));
            }
        }
    }

    // The reviewed failure: six members leave by the lip drop and return by the ladder while the
    // crate stands in the layout. #874 S3: the crossings are the ship links' own; what the crate can
    // still take away is the geometry on either side of them - the deck spawn, the staging slots,
    // the ladder staging ring and the seats.
    private static void SixActors(GameObject ship, BlacksiteLandingAccess access, Vector3 exit, Quaternion rotation)
    {
        Transform door = null; foreach (var t in ship.GetComponentsInChildren<Transform>(true)) if (t.name == "AnimatedShipDoor") door = t;
        foreach (var c in door.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        Physics.SyncTransforms();
        var data = BlacksiteShipNavigation.Build(ship.transform, door); Cleanup.Add(data);
        var shipNav = NavMesh.AddNavMeshData(data);
        var links = BlacksiteShipNavigation.ConnectAccess(ship.transform, ship.transform.TransformPoint(access.DropLandingLocal),
            ship.transform.TransformPoint(access.LadderMountLocal), access.LadderTopLocal);
        Check(BlacksiteShipNavigation.TryEgressSlots(ship.transform, exit, 6, ~0, out var destinations, out var slotWhy), "six ground staging slots with the crate deployed: " + slotWhy);
        var actors = new GameObject[6]; var occupied = new List<Vector3>();
        for (int i = 0; i < 6; i++)
        {
            actors[i] = new GameObject("CargoRaider" + i); Cleanup.Add(actors[i]);
            Vector3 desired = ship.transform.TransformPoint(new Vector3(i % 2 == 0 ? -.65f : .65f, .1f, 5.3f - i / 2 * 1.35f));
            Check(BlacksiteShipNavigation.TryDeploymentSlot(ship.transform, actors[i].transform, desired, ship.transform.Find("DoorApproach").position, occupied, ~0, out var slot), "deck spawn member=" + i);
            actors[i].transform.position = slot; occupied.Add(slot);
        }
        // The return by the ladder, from the staging points beside the mount.
        Vector3 mount = ship.transform.TransformPoint(access.LadderMountLocal);
        Vector3 outward = ship.transform.right * access.LadderOutward, staging = mount + outward * 2f;
        var staged = new List<Vector3>();
        for (int m = 0; m < 6; m++)
        {
            bool placed = false;
            for (int i = 0; i < 12 && !placed; i++)
            {
                Vector3 candidate = staging + Quaternion.Euler(0, m * 75f + i * 30f, 0) * Vector3.forward * (i < 6 ? 2.6f : 4.2f);
                if (!BlacksiteLandingGeometry.TryFloorNav(candidate, ~0, out var point, .6f)) continue;
                bool separated = true; foreach (var other in staged) if (Vector3.Distance(other, point) < 1.2f) separated = false;
                if (!separated || BlacksiteHullBlockers.InsideFootprint(ship.transform.InverseTransformPoint(point), .45f)) continue;
                if (!BlacksitePhysicalStep.CanOccupy(actors[m].transform, point, ~0)) continue;
                actors[m].transform.position = point; staged.Add(point); placed = true;
            }
            Check(placed, "member " + m + " stages beside the ladder with the crate deployed");
        }
        var boardedPositions = new List<Vector3>();
        Check(BlacksiteShipNavigation.TryBoardingSlot(ship.transform, actors[0].transform,
            ship.transform.Find("DoorApproach").position, boardedPositions, ~0, out var witnessSeat),
            "the physically aboard witness has a separate validated seat");
        Check(BlacksiteShipNavigation.InBoardingArea(ship.transform, witnessSeat), "the witness seat is inside the boarding area");
        boardedPositions.Add(witnessSeat);
        int[] order = { 4, 5, 2, 3, 0, 1 };
        foreach (int member in order)
        {
            Check(BlacksiteShipNavigation.TryBoardingSlot(ship.transform, actors[member].transform, ship.transform.Find("DoorApproach").position, boardedPositions, ~0, out var seat), "boarding slot for member " + member);
            foreach (var passenger in boardedPositions)
                Check(Vector3.ProjectOnPlane(passenger - seat, Vector3.up).magnitude >= 1.12f,
                    "returning member " + member + " keeps body width from the witness and earlier passengers");
            boardedPositions.Add(seat);
        }
        foreach (var link in links) link.Remove(); shipNav.Remove();
        foreach (var actor in actors) { Object.DestroyImmediate(actor); Cleanup.Remove(actor); }
        Physics.SyncTransforms();
    }

    // Obstacles leave one acceptable sector: the layout must find it rather than give up.
    private static void NarrowSite(GameObject ship, BlacksiteLandingAccess access, Vector3 rendezvous, Vector3 exit,
        Vector3[] groundRoute, Vector3 cartStaging, Vector3 entrance, Quaternion rotation, Vector3 footCenter, Vector3 footHalf)
    {
        // Radial wedge walls out to the widest ring on every bearing but one, leaving a single
        // usable window 90 degrees off the ship's heading. The wedges start beyond the rendezvous
        // point so the drop landing and the passage corridor are not themselves walled in.
        var walls = new List<GameObject>();
        for (int i = 0; i < 12; i++)
        {
            if (i == 3) continue;
            var bearing = rotation * Quaternion.Euler(0, i * 30f, 0);
            Vector3 at = rendezvous + bearing * Vector3.forward * 7.5f;
            var wall = Box("NarrowClutter" + i, at + Vector3.up * 2.5f, new Vector3(2.4f, 7f, 9f));
            wall.transform.rotation = bearing; walls.Add(wall);
        }
        Physics.SyncTransforms();
        var lanes = BlacksiteCargoLayout.Reserve(ship.transform, access, rendezvous, exit, groundRoute, cartStaging, entrance);
        bool found = false; string why = "not attempted", sacrificed = "none"; Vector3 site = default;
        for (int attempt = 0; attempt < BlacksiteCargoLayout.MaxAttempts && !found; attempt++)
            found = BlacksiteCargoLayout.TrySite(ship.transform, rotation, rendezvous, lanes, footCenter, footHalf, ~0, attempt, out site, out sacrificed, out why);
        Check(found, "a narrow but valid alternative site is found: " + why);
        Vector3 window = Quaternion.Inverse(rotation) * (site - rendezvous);
        Check(Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(window.x, window.z) * Mathf.Rad2Deg, 90f)) < 25f,
            "the site found is the one open bearing window: " + window.ToString("F2"));
        Debug.Log($"narrow cargo site: {site.ToString("F2")} window={window.ToString("F2")} sacrificed={sacrificed}");
        AssertClear(ship.transform, rotation, lanes, site, footCenter, footHalf, 1);
        foreach (var wall in walls) { Object.DestroyImmediate(wall); Cleanup.Remove(wall); }
        Physics.SyncTransforms();
    }

    // No site at all: a solid ring out to the widest attempt. Every attempt refuses, so the
    // deployment enters its retained state instead of dropping the crate into the corridor.
    // #874 Q5: the band-of-walls row that forced the strict attempt to refuse is gone with the
    // guard ring it starved (Q6 replaced the ring with a patrol loop); the attempt ladder's own
    // releases are named by Sacrificed and are still what the narrow row above walks.
    private static void Blocked(GameObject ship, BlacksiteLandingAccess access, Vector3 rendezvous, Vector3 exit,
        Vector3[] groundRoute, Vector3 cartStaging, Vector3 entrance, Quaternion rotation, Vector3 footCenter, Vector3 footHalf)
    {
        var lanes = BlacksiteCargoLayout.Reserve(ship.transform, access, rendezvous, exit, groundRoute, cartStaging, entrance);
        var slab = Box("SolidRing", rendezvous + Vector3.up * 4f, new Vector3(2f * (BlacksiteCargoLayout.MaxRing + 6f), 12f, 2f * (BlacksiteCargoLayout.MaxRing + 6f)));
        Physics.SyncTransforms();
        for (int attempt = 0; attempt < BlacksiteCargoLayout.MaxAttempts; attempt++)
            Check(!BlacksiteCargoLayout.TrySite(ship.transform, rotation, rendezvous, lanes, footCenter, footHalf, ~0, attempt, out _, out _, out var blockedWhy),
                "attempt " + attempt + " refuses a wholly blocked layout: " + blockedWhy);
        Object.DestroyImmediate(slab); Cleanup.Remove(slab);
        Physics.SyncTransforms();
    }

    // The same footprint changes owner, rather than moving the cargo to a separate cable.
    private static void Hover(GameObject shipPrefab, GameObject crate, Vector3 footCenter, Vector3 footHalf)
    {
        Box("HoverGround", new Vector3(0, -.1f, 0), new Vector3(220, .2f, 220)); Physics.SyncTransforms();
        var nav = FloorNavigation(Quaternion.identity);
        var rotation = Quaternion.Euler(0, MarchYaw, 0);
        Vector3 landing = rotation * new Vector3(0, 0, BlacksiteLandingGearPolicy.DropZ);
        var origin = landing - rotation * BlacksiteRappelGeometry.CableTopLocal + Vector3.up * 9f;
        Check(BlacksiteRappelGeometry.TryAccess(origin, rotation, ~0, FootToDeck, 6, out var access, out var exit, out var why)
            && BlacksiteFlightCorridor.Clear(origin, rotation, ~0, null, out access.Altitude, out why),
            "a hover deployment site validates: " + why);
        var ship = Object.Instantiate(shipPrefab); Cleanup.Add(ship);
        ship.transform.SetPositionAndRotation(origin, rotation); BlacksiteBoardingGeometry.Apply(ship.transform); Physics.SyncTransforms();
        Vector3 touchdown = ship.transform.TransformPoint(access.DropLandingLocal);
        Vector3 cartStaging = touchdown + ship.transform.forward * 4f;
        Vector3 forward = Vector3.ProjectOnPlane(ship.transform.forward, Vector3.up).normalized;
        // #874 Q5 (F2): the 23 September round 1 station - the facility door 2 m beside the rope
        // foot (log 6461). The shared touchdown is refused before the crate leaves the deck,
        // naming the door, rather than lowered and hauled back up.
        Vector3 doorstep = touchdown + Vector3.ProjectOnPlane(ship.transform.right, Vector3.up).normalized * 2f;
        var doorstepLanes = BlacksiteCargoLayout.CableLanes(forward, exit, exit, null, cartStaging, doorstep);
        Check(!BlacksiteCargoLayout.TryCableSite(touchdown, rotation, exit, doorstepLanes, footCenter, footHalf, ~0, out _, out var doorstepWhy)
            && doorstepWhy.Contains("entrance door"),
            "a rope foot 2 m from the entrance door is refused before the crate is lowered: " + doorstepWhy);
        // The same station with its door 20 m ahead: every station lane clears.
        Vector3 entrance = touchdown + forward * 20f;
        var lanes = BlacksiteCargoLayout.CableLanes(forward, exit, exit, null, cartStaging, entrance);
        Check(BlacksiteCargoLayout.TryCableSite(touchdown, rotation, exit, lanes, footCenter, footHalf, ~0, out var site, out var siteWhy),
            "the shared touchdown supports the measured cargo and its loading approach: " + siteWhy);
        Check(Vector3.ProjectOnPlane(site - touchdown, Vector3.up).sqrMagnitude < .0001f
            && Mathf.Abs(site.y + footCenter.y - footHalf.y - touchdown.y) < .01f,
            "the cargo bottom touches the exact soldier touchdown, not another site");
        var spawned = Object.Instantiate(crate); Cleanup.Add(spawned);
        spawned.transform.SetPositionAndRotation(site, rotation); Physics.SyncTransforms();
        Vector3 loading = BlacksiteCargoLayout.LoadingPoint(site, rotation, true);
        AssertLanesWalkable(lanes, spawned.transform, "the shared-rope cache");
        Check(BlacksiteLandingGeometry.TryFloorNav(loading, ~0, out loading, .6f), "the shared-rope cache's loading approach has navigable floor");
        Check(BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, exit, loading, ~0, out _, out var loadWhy),
            "the grounded shared-rope cache remains reachable for loading: " + loadWhy);
        Check(!BlacksitePhysicalStep.CanOccupy(BlacksitePhysicalStep.ProbeTransform, touchdown, ~0),
            "a real grounded cache occupies the rope foot, so personnel must wait for its hoist");
        Check(!BlacksiteCargoLayout.TryCableSite(touchdown, rotation, exit, lanes, footCenter, footHalf, ~0, out _, out _),
            "an occupied touchdown is refused rather than replaced with a different cargo site");
        Object.DestroyImmediate(spawned); Cleanup.Remove(spawned); Physics.SyncTransforms();
        Check(BlacksitePhysicalStep.CanOccupy(BlacksitePhysicalStep.ProbeTransform, touchdown, ~0),
            "removing the cache from the shared foot restores personnel access");
        Debug.Log($"hover shared touchdown: {touchdown.ToString("F2")} cargo={site.ToString("F2")}");
        nav.Remove(); Clear();
    }
}
