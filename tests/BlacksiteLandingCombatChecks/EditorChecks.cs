using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Object = UnityEngine.Object;
public static class BlacksiteLandingCombatChecks
{
    private static int checks;
    private static readonly List<Object> Cleanup = new List<Object>();
    // Measured visible Blacksite landing feet, independent of the crew landing datum.
    private const float FootToDeck = BlacksiteLandingGearPolicy.DefaultFootToDeck;
    public static void Run()
    {
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (NavMesh.GetSettingsCount() == 0) NavMesh.CreateSettings();
            var args = Environment.GetCommandLineArgs();
            var bundle = AssetBundle.LoadFromFile(args[Array.IndexOf(args, "-blacksiteBundlePath") + 1]);
            var prefab = bundle.LoadAsset<GameObject>("BlacksiteShip");
            Check(BlacksiteLandingGeometry.ConfigureShip(prefab.transform, out var why), "versioned measured ship geometry: " + why);
            int selectedIndex = Array.IndexOf(args, "-blacksiteCheck");
            string selected = selectedIndex < 0 ? "All" : selectedIndex + 1 < args.Length ? args[selectedIndex + 1] : "";
            bool cargoOnly = string.Equals(selected, "Cargo", StringComparison.OrdinalIgnoreCase);
            bool rappelOnly = string.Equals(selected, "Rappel", StringComparison.OrdinalIgnoreCase);
            bool landingOnly = string.Equals(selected, "Landing", StringComparison.OrdinalIgnoreCase);
            if (!cargoOnly && !rappelOnly && !landingOnly && !string.Equals(selected, "All", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("-blacksiteCheck requires All, Cargo, Rappel or Landing");
            if (cargoOnly)
            {
                BlacksiteCargoChecks.Run(prefab);
                string cargoSummary = "PASS Blacksite cargo layout checks: " + BlacksiteCargoChecks.Checks;
                File.WriteAllText(Path.Combine(Application.dataPath, "../results.txt"), cargoSummary);
                Debug.Log(cargoSummary); EditorApplication.Exit(0); return;
            }
            if (rappelOnly)
            {
                BlacksiteRappelChecks.Check(bundle);
                const string rappelSummary = "PASS Blacksite cable geometry checks";
                File.WriteAllText(Path.Combine(Application.dataPath, "../results.txt"), rappelSummary);
                Debug.Log(rappelSummary); EditorApplication.Exit(0); return;
            }
            if (landingOnly)
            {
                LandingJudgeRows();
                string landingSummary = "PASS Blacksite landing judge rows: " + checks;
                File.WriteAllText(Path.Combine(Application.dataPath, "../results.txt"), landingSummary);
                Debug.Log(landingSummary); EditorApplication.Exit(0); return;
            }
            SupportAndRoutes(); GroundNavigationTolerance(); NativeGroundHeight(); OffNavEntrance(); ShotgunAndQueue(); DoorwayStalls();
            LandingJudgeRows();
            // #874: the deployed cargo layout, on the recorded March pose with the real crate prefab.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); BlacksiteCargoChecks.Run(prefab);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); ShipPassage();
            Debug.Log("PASS core Blacksite geometry and ship deck links: " + checks);
            BlacksiteRappelChecks.Check(bundle); BlacksiteMoonChecks.Run(); BlacksiteWorldLadderChecks.Check();
            string summary = "PASS Blacksite landing/combat checks: " + checks + " (cargo layout: " + BlacksiteCargoChecks.Checks + ")";
            File.WriteAllText(Path.Combine(Application.dataPath, "../results.txt"), summary);
            Debug.Log(summary); EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    private static void Check(bool okay, string name) { checks++; if (!okay) throw new Exception(name); }
    private static GameObject Box(string name, Vector3 pos, Vector3 size, int layer = 0)
    { var go = new GameObject(name); go.layer = layer; go.transform.position = pos; go.AddComponent<BoxCollider>().size = size; Cleanup.Add(go); return go; }
    private static void Clear() { foreach (var obj in Cleanup) if (obj != null) Object.DestroyImmediate(obj); Cleanup.Clear(); Physics.SyncTransforms(); }
    // Modifier volumes mark the ground Not Walkable even under a tall hull. Baking the boxes
    // as geometry leaves walkable ground under their upper faces once there is headroom.
    // TouchdownChecks separately verifies this against actual player-loop obstacle carving.
    private static NavMeshDataInstance FloorNavigation(float slope = 0, (Vector3 origin, Quaternion rotation)? hull = null)
    {
        var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(100, .2f, 100), transform = Matrix4x4.TRS(new Vector3(0, -.1f, 0), Quaternion.Euler(slope,0,0), Vector3.one), area = 0 } };
        if (hull.HasValue) foreach (var spec in BlacksiteHullBlockers.Fixed)
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, size = spec.Size, transform = Matrix4x4.TRS(hull.Value.origin + hull.Value.rotation * spec.Center, hull.Value.rotation, Vector3.one), area = 1 });
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources, new Bounds(Vector3.zero, new Vector3(100, 10, 100)), Vector3.zero, Quaternion.identity);
        Cleanup.Add(data); return NavMesh.AddNavMeshData(data);
    }
    // #873: the ship lands on four gear feet; the deck sits the measured height above the highest.
    private static void SupportAndRoutes()
    {
        var floor = Box("Ground", new Vector3(0, -.1f, 0), new Vector3(100, .2f, 100)); Physics.SyncTransforms();
        Check(BlacksiteLandingGeometry.TrySupport(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out var origin, out var flatWhy), "flat supported landing accepted: " + flatWhy);
        Check(Mathf.Abs(origin.y - FootToDeck) < .03f, "deck sits the measured height above the gear feet: y=" + origin.y);
        Check(BlacksiteLandingGeometry.LastSupportDetail.StartsWith("feet=[FL"), "support detail names the feet: " + BlacksiteLandingGeometry.LastSupportDetail);
        FlightCorridor(origin);
        floor.transform.rotation = Quaternion.Euler(0, 0, 4); Physics.SyncTransforms();
        Check(BlacksiteLandingGeometry.TryGroundPlacement(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out var bankedOrigin, out var bankedRotation, out var bankedWhy), "four-degree terrain supports the measured feet: " + bankedWhy);
        Check(Vector3.Angle(Vector3.up, bankedRotation * Vector3.up) <= 8.01f, "absolute tilt cap");
        Check(BlacksiteLandingGeometry.LastSupportRays <= 12 && BlacksiteLandingGeometry.LastTotalSupportRays <= 24 && BlacksiteLandingGeometry.LastPoseCount <= 2, "bounded support probes and poses");
        floor.transform.rotation = Quaternion.Euler(0, 0, 25); Physics.SyncTransforms();
        Check(!BlacksiteLandingGeometry.TryGroundPlacement(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out _, out _, out _), "steep terrain cannot relax the tilt cap");
        floor.transform.rotation = Quaternion.identity;
        var ridge = Box("AdamanceTerrain", new Vector3(0, 2.5f, 0), new Vector3(3, 5, 3)); Physics.SyncTransforms();
        Check(!BlacksiteLandingGeometry.TrySupport(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out _, out _), "terrain cannot penetrate hull/deck regardless of its name");
        Object.DestroyImmediate(ridge);
        var ceiling = Box("floor_roof", new Vector3(0, FootToDeck + 3, 0), new Vector3(3, .5f, 3)); Physics.SyncTransforms();
        Check(!BlacksiteLandingGeometry.TrySupport(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out _, out _), "overhead intrusion rejected"); Object.DestroyImmediate(ceiling);
        // Empty space between legs is usable; a low central bump is not an imaginary belly slab.
        var bump = Box("LowCentralBump", new Vector3(0, .1f, 0), new Vector3(.5f, .2f, .5f)); Physics.SyncTransforms();
        Check(BlacksiteLandingGeometry.TrySupport(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out _, out var bumpWhy), "non-penetrating central bump allowed: " + bumpWhy); Object.DestroyImmediate(bump);
        var pads = new List<GameObject>();
        foreach (int i in new[] { 0, 3 }) { var f = BlacksiteLandingGearPolicy.Feet[i]; pads.Add(Box("DiagonalPad", new Vector3(f.X, .175f + (i == 3 ? .17916f : 0), f.Z), new Vector3(.8f, .35f, .8f))); }
        Physics.SyncTransforms();
        Check(BlacksiteLandingGeometry.TrySupport(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out _, out var saddleWhy), "two diagonal contacts straddle the centroid: " + saddleWhy);
        foreach (var pad in pads) Object.DestroyImmediate(pad); pads.Clear();
        foreach (int i in new[] { 0, 1 }) { var f = BlacksiteLandingGearPolicy.Feet[i]; pads.Add(Box("BowPad", new Vector3(f.X, .25f, f.Z), new Vector3(.8f, .5f, .8f))); }
        Physics.SyncTransforms();
        Check(!BlacksiteLandingGeometry.TrySupport(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out _, out _), "bow-only contacts do not support the centre");
        foreach (var pad in pads) Object.DestroyImmediate(pad);
        var foot = BlacksiteLandingGearPolicy.Feet[0];
        var pin = Box("Pin", new Vector3(foot.X, .4f, foot.Z), new Vector3(.02f, .8f, .02f)); Physics.SyncTransforms();
        Check(!BlacksiteLandingGeometry.TrySupport(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out _, out _), "single pin cannot pass the foot patch rule"); Object.DestroyImmediate(pin); Physics.SyncTransforms();
        var nav = FloorNavigation(); Physics.SyncTransforms();
        Check(BlacksiteBoardingGeometry.TryAccess(origin,Quaternion.identity,~0,FootToDeck,out var access,out _,out var accessWhy,members:10),"configured ten-member ground staging preflight: "+accessWhy);
        Check(Mathf.Abs(access.DropHeight-(FootToDeck+BlacksiteBoardingGeometry.Lip.y))<.03f,"the drop is the lip height above the ground: "+access.DropHeight);
        Check(Mathf.Abs(access.DropLandingLocal.z-BlacksiteLandingGearPolicy.DropZ)<.05f && Mathf.Abs(access.DropLandingLocal.y+FootToDeck)<.03f,"drop landing lies beyond the lip at ground level: "+access.DropLandingLocal);
        Check(access.HasLadder && access.LadderIndex==0,"preflight chooses the starboard foot outside the future hull carve: "+access.LadderSide);
        Check(Mathf.Abs(access.LadderMountLocal.x-(6f+BlacksiteLandingGearPolicy.LadderMountOut))<.05f && Mathf.Abs(access.LadderTopLocal.x-(6f-BlacksiteLandingGearPolicy.LadderTopIn))<.01f,"ladder mount is outboard and the top inboard of the rungs");
        // Off the three probe columns (x -1.2, 0, 1.2) but inside the standing capsule at the landing.
        var crate=Box("Crate",new Vector3(.5f,.3f,BlacksiteLandingGearPolicy.DropZ),new Vector3(.6f,.6f,.6f));Physics.SyncTransforms();
        Check(!BlacksiteBoardingGeometry.TryAccess(origin,Quaternion.identity,~0,FootToDeck,out _,out _,out var crateWhy) && crateWhy.Contains("drop landing occupied by Crate"),"a crate on the landing is named: "+crateWhy);
        Object.DestroyImmediate(crate);
        var dropWall=Box("DropWall",new Vector3(0,1.2f,12.05f),new Vector3(3,2.4f,.2f));Physics.SyncTransforms();
        Check(!BlacksiteBoardingGeometry.TryAccess(origin,Quaternion.identity,~0,FootToDeck,out _,out _,out var wallWhy) && wallWhy.Contains("drop column intersects DropWall"),"a wall across the fall column is named: "+wallWhy);
        Object.DestroyImmediate(dropWall);
        // Pillars taller than the probe window: the ground under them is found and the standing capsule names them.
        var portBlock=Box("PortBlock",new Vector3(-4.5f-BlacksiteLandingGearPolicy.LadderMountOut,3f,8.1f),new Vector3(.6f,6f,.6f));Physics.SyncTransforms();
        Check(BlacksiteBoardingGeometry.TryAccess(origin,Quaternion.identity,~0,FootToDeck,out var starboard,out _,out var portWhy) && starboard.LadderIndex==0,"a blocked port foot falls back to the starboard ladder: "+portWhy);
        var starboardBlock=Box("StarboardBlock",new Vector3(6f+BlacksiteLandingGearPolicy.LadderMountOut,3f,-4.73f),new Vector3(.6f,6f,.6f));Physics.SyncTransforms();
        Check(!BlacksiteBoardingGeometry.TryAccess(origin,Quaternion.identity,~0,FootToDeck,out _,out _,out var noLadderWhy) && noLadderWhy.Contains("no ladder foot") && noLadderWhy.Contains("PortBlock") && noLadderWhy.Contains("StarboardBlock"),"both feet blocked rejects the site and names both blockers: "+noLadderWhy);
        Object.DestroyImmediate(portBlock);Object.DestroyImmediate(starboardBlock);Physics.SyncTransforms();
        var incremental=new BlacksiteLandingGeometry.RouteCheck(BlacksitePhysicalStep.ProbeTransform,new Vector3(-8,0,0),new Vector3(8,0,0),~0);
        incremental.Advance(1);Check(!incremental.Complete,"route validation yields between sample batches");
        Check(BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, new Vector3(-8,0,0), new Vector3(8,0,0), ~0, out _, out _), "flat complete physical route accepted");
        Check(BlacksiteLandingGeometry.WalkCorners(BlacksitePhysicalStep.ProbeTransform, new[] { new Vector3(-8,.38f,0), new Vector3(8,.38f,0) }, ~0, out _), "native terrain-height approximation is resolved before measuring physical steps");
        var wall = Box("RouteWall", new Vector3(0,1.5f,0), new Vector3(.4f,3,20)); Physics.SyncTransforms();
        Check(!BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, new Vector3(-8,0,0), new Vector3(8,0,0), ~0, out _, out _), "complete baked route crossing physical wall rejected");
 Object.DestroyImmediate(wall);
        Object.DestroyImmediate(floor);
        Box("LeftFloor", new Vector3(-27.5f,-.1f,0), new Vector3(49,.2f,100)); Box("RightFloor", new Vector3(27.5f,-.1f,0), new Vector3(49,.2f,100)); Physics.SyncTransforms();
        Check(!BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, new Vector3(-8,0,0), new Vector3(8,0,0), ~0, out _, out _), "virtual route across an unsupported gap rejected");
        Check(!BlacksiteLandingGeometry.TrySupport(Vector3.zero,Quaternion.identity,~0,FootToDeck,out _,out var ledgeWhy) && (ledgeWhy.Contains("gear patch") || ledgeWhy.Contains("gear feet")), "a gear foot over a gap cannot borrow a nearby floor: "+ledgeWhy);
        Check(!BlacksiteLandingGeometry.WalkCorners(BlacksitePhysicalStep.ProbeTransform, new[] { new Vector3(-8,.38f,0), new Vector3(8,.38f,0) }, ~0, out _), "height correction cannot bridge unsupported ground");
        nav.Remove(); Clear();
        Box("SupportedFeetOnly", new Vector3(0, -.1f, -1), new Vector3(9, .2f, 12)); Physics.SyncTransforms();
        Check(BlacksiteLandingGeometry.TrySupport(Vector3.zero, Quaternion.identity, ~0, FootToDeck, out _, out var overhangWhy),
            "supported gear does not require ground beneath overhanging catwalks: " + overhangWhy);
        Clear();
    }
    // #1233 S7: the one flight corridor on unknown geometry. A flat site's corridor is clear at the
    // ladder's floor; a slab over the descent column (over the whole deck, and over the stern's edge
    // alone) and a wall across every rung of the horizontal leg each refuse the pose by name; a wall
    // across the low rungs only lifts the proven altitude; the leg is swept at the catwalk's measured
    // width at each rung (a post under its edge lifts the altitude, one beyond the deck footprint does
    // not); and the flight the ship flies - Point forward, 1 - t in reverse - climbs the column first
    // and only then travels the leg, every sample of it clear for the whole hull, at the floor and at a
    // lifted altitude alike.
    private static void FlightCorridor(Vector3 origin)
    {
        var yaw = Quaternion.identity; const float floor = BlacksiteFlightCorridor.MinAltitude;
        Check(BlacksiteFlightCorridor.Clear(origin, yaw, ~0, null, out float altitude, out var clearWhy) && altitude == floor, "flat site corridor is clear at the ladder's floor: " + altitude + " " + clearWhy);
        Check(BlacksiteFlightCorridor.Point(origin, yaw, floor, 0f) == BlacksiteFlightCorridor.Entry(origin, yaw, floor) && BlacksiteFlightCorridor.Point(origin, yaw, floor, 1f) == origin, "the corridor runs from Entry to the pose");
        var roof = Box("ColumnRoof", origin + Vector3.up * 20f, new Vector3(30, .5f, 30)); Physics.SyncTransforms();
        Check(!BlacksiteFlightCorridor.Clear(origin, yaw, ~0, null, out _, out var roofWhy) && roofWhy.Contains("descent column blocked by ColumnRoof"), "a slab over the descent column is named: " + roofWhy);
        Object.DestroyImmediate(roof);
        // Over the stern's last half metre only (the measured plate, again): the column is the whole deck.
        var stern = Box("SternSlab", origin + Vector3.up * 20f + Vector3.back * (BlacksiteLandingGearPolicy.CatwalkHalfLength - .25f), new Vector3(30, .5f, .5f)); Physics.SyncTransforms();
        Check(!BlacksiteFlightCorridor.Clear(origin, yaw, ~0, null, out _, out var sternWhy) && sternWhy.Contains("descent column blocked by SternSlab"), "the column is swept for the catwalk's measured length: " + sternWhy);
        Object.DestroyImmediate(stern);
        Vector3 across = BlacksiteFlightCorridor.Heading(yaw) * 90f, mid = Vector3.up * ((floor + BlacksiteFlightCorridor.MaxAltitude) * .5f);
        var wall = Box("CorridorWall", origin + mid + across, new Vector3(30, 60, .5f)); Physics.SyncTransforms();
        Check(!BlacksiteFlightCorridor.Clear(origin, yaw, ~0, null, out _, out var wallWhy) && wallWhy.Contains("flight corridor blocked by CorridorWall"), "a wall across every rung of the horizontal leg is named: " + wallWhy);
        Object.DestroyImmediate(wall);
        Vector3 leg = BlacksiteFlightCorridor.Top(origin, floor) + across;
        var low = Box("LowWall", leg, new Vector3(30, 20, .5f)); Physics.SyncTransforms();
        Check(BlacksiteFlightCorridor.Clear(origin, yaw, ~0, null, out float lifted, out var lowWhy) && lifted > floor + BlacksiteFlightCorridor.AltitudeStep, "a wall across the low rungs lifts the proven altitude: " + lifted + " " + lowWhy);
        bool liftedClear = FlightClear(origin, yaw, lifted, ~0, null, out var liftedWhy), liftedShaped = FlightShape(origin, yaw, lifted, out var liftedShape);
        Check(liftedClear && liftedShaped, "the lifted corridor's flight clears the wall and climbs first: " + liftedWhy + " " + liftedShape);
        Check(!FlightClear(origin, yaw, floor, ~0, null, out _), "the floor's flight would have crossed the wall, so the lift is what keeps the hull off it");
        Object.DestroyImmediate(low);
        // Measured from the bundle, not from the corridor's own envelope: a post the real catwalk would
        // hit must lift the leg, and one beyond the deck footprint must not.
        float plate = BlacksiteLandingGearPolicy.CatwalkHalfWidth, footprint = BlacksiteHullBlockers.FootprintHalfWidth;
        var inside = Box("EdgePostInside", leg + Vector3.right * (plate - .25f), new Vector3(.5f, 20, .5f)); Physics.SyncTransforms();
        Check(BlacksiteFlightCorridor.Clear(origin, yaw, ~0, null, out float postAltitude, out var insideWhy) && postAltitude > floor, "the leg is swept at the catwalk's measured width, not as a ray: " + postAltitude + " " + insideWhy);
        Object.DestroyImmediate(inside);
        var outside = Box("EdgePostOutside", leg + Vector3.right * (footprint + .5f), new Vector3(.5f, 20, .5f)); Physics.SyncTransforms();
        Check(BlacksiteFlightCorridor.Clear(origin, yaw, ~0, null, out postAltitude, out var outsideWhy) && postAltitude == floor, "a post beyond the deck footprint does not lift the leg: " + postAltitude + " " + outsideWhy);
        Object.DestroyImmediate(outside); Physics.SyncTransforms();
        Check(FlightClear(origin, yaw, floor, ~0, null, out var flownWhy), "every sample of the flown corridor is clear for the whole hull, forward and in reverse: " + flownWhy);
        Check(FlightShape(origin, yaw, floor, out var shapeWhy), "the reverse flight climbs the column before it travels the leg: " + shapeWhy);
        DepartureHide(origin, yaw);
    }
    private static readonly Collider[] FlightOverlaps = new Collider[16];
    // The bundle's measured catwalk plate (BlacksiteLandingGearPolicy), not the corridor's own envelope:
    // the oracle the sweep is judged against must not share its box.
    private static readonly Vector3 PlateHalf = new Vector3(BlacksiteLandingGearPolicy.CatwalkHalfWidth, 0, BlacksiteLandingGearPolicy.CatwalkHalfLength);
    // The flown path, sampled every half metre in the order the ship flies it out (1 - t) and back (t),
    // asked independently of the sweep: aloft, the plate-wide hull from the gear feet to the hull top
    // must overlap nothing; below the pods' clearance only its part from the catwalk underside up
    // must, since the pods are in the terrain there by design. `blocker` non-null narrows the answer
    // to that one unknown obstacle.
    internal static bool FlightClear(Vector3 origin, Quaternion yaw, float altitude, int mask, Collider blocker, out string why)
    {
        const float top = BlacksiteLandingGeometry.HullTop, feet = -BlacksiteLandingGearPolicy.MaxFootToDeck, deck = BlacksiteLandingGearPolicy.CatwalkUnderside;
        int steps = Mathf.CeilToInt((BlacksiteFlightCorridor.Metres + altitude) * 2f);
        for (int direction = 0; direction < 2; direction++)
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps; if (direction == 1) t = 1f - t;
                Vector3 at = BlacksiteFlightCorridor.Point(origin, yaw, altitude, t);
                bool aloft = at.y - origin.y >= BlacksiteLandingGeometry.MaximumRelief + .5f;
                Vector3 half = PlateHalf + Vector3.up * ((top - (aloft ? feet : deck)) * .5f), center = new Vector3(0, top - half.y, 0);
                int count = Physics.OverlapBoxNonAlloc(at + yaw * center, half, FlightOverlaps, yaw, mask, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < count; k++)
                    if (blocker == null || FlightOverlaps[k] == blocker)
                    { why = (direction == 0 ? "outbound" : "inbound") + " t=" + t.ToString("0.000") + (aloft ? " hull" : " deck-up hull") + " overlaps " + FlightOverlaps[k].name + " at " + at.ToString("F1"); return false; }
            }
        why = null; return true;
    }
    internal static bool FlightShape(Vector3 origin, Quaternion yaw, float altitude, out string why)
    {
        float lastRise = -1f, lastOut = -1f; Vector3 top = BlacksiteFlightCorridor.Top(origin, altitude);
        for (int i = 0; i <= 400; i++)
        {
            float t = i / 400f; Vector3 at = BlacksiteFlightCorridor.Point(origin, yaw, altitude, 1f - t);
            float rise = at.y - origin.y, outward = Vector3.ProjectOnPlane(at - top, Vector3.up).magnitude;
            bool column = t <= 1f - BlacksiteFlightCorridor.LegShare + 1e-4f;
            if (column && (outward > .01f || rise < lastRise - 1e-3f)) { why = "t=" + t.ToString("0.000") + " left the column early: rise=" + rise.ToString("0.00") + " out=" + outward.ToString("0.00"); return false; }
            if (!column && (Mathf.Abs(rise - altitude) > .01f || outward < lastOut - 1e-3f)) { why = "t=" + t.ToString("0.000") + " left the altitude on the leg: rise=" + rise.ToString("0.00") + " out=" + outward.ToString("0.00"); return false; }
            lastRise = rise; lastOut = outward;
        }
        why = null; return true;
    }
    // #1702 S8 (D3): a ground departure is gone at the top of its climb. Every peer hides the hull from the replicated
    // instant lift-off + DepartureHideFraction x duration (a departure fraction at or past DepartureHideFraction); the
    // host despawns it on DepartureDone. (a) The hide share is the column's end, LegShare. (b) The first departure fraction
    // whose flown share reaches it is DepartureHideFraction, and there Point is the corridor Top, at the floor and at the
    // ceiling, with the hull still climbing a hundredth of the departure earlier. (c) Across the whole departure the host
    // never despawns before every peer hides, and it does despawn at the hide point.
    private static void DepartureHide(Vector3 origin, Quaternion yaw)
    {
        float hide = BlacksiteFlightCorridor.DepartureHideFraction, firstReach = float.NaN, early = float.NaN;
        Check(BlacksiteFlightCorridor.HideShare == BlacksiteFlightCorridor.LegShare, "the departure hides the hull at the column's end: hideShare=" + BlacksiteFlightCorridor.HideShare + " legShare=" + BlacksiteFlightCorridor.LegShare);
        for (int i = 0; i <= 100000; i++)
        {
            float f = i / 100000f;
            if (float.IsNaN(firstReach) && BlacksiteFlightCorridor.DepartureShare(f) <= BlacksiteFlightCorridor.HideShare) firstReach = f;
            if (float.IsNaN(early) && BlacksiteFlightCorridor.DepartureDone(f) && f < hide) early = f;
        }
        float offTop = 0f, below = float.PositiveInfinity;
        foreach (float altitude in new[] { BlacksiteFlightCorridor.MinAltitude, BlacksiteFlightCorridor.MaxAltitude })
        {
            Vector3 top = BlacksiteFlightCorridor.Top(origin, altitude);
            offTop = Mathf.Max(offTop, Mathf.Max(Vector3.Distance(BlacksiteFlightCorridor.Point(origin, yaw, altitude, BlacksiteFlightCorridor.DepartureShare(hide)), top),
                Vector3.Distance(BlacksiteFlightCorridor.Point(origin, yaw, altitude, BlacksiteFlightCorridor.DepartureShare(firstReach)), top)));
            below = Mathf.Min(below, top.y - BlacksiteFlightCorridor.Point(origin, yaw, altitude, BlacksiteFlightCorridor.DepartureShare(hide - .01f)).y);
        }
        Check(firstReach >= hide && firstReach - hide < 2e-5f && offTop <= 1e-3f && below > 1e-3f, "the flown share first reaches the hide share at DepartureHideFraction, on the corridor Top: hide="
            + hide.ToString("0.00000") + " firstReach=" + firstReach.ToString("0.00000") + " offTop=" + offTop.ToString("0.0000") + "m below=" + below.ToString("0.000") + "m");
        Check(float.IsNaN(early) && BlacksiteFlightCorridor.DepartureDone(hide), "the host never despawns the departing hull before every peer hides it, and despawns at the hide point: early="
            + early.ToString("0.00000") + " doneAtHide=" + BlacksiteFlightCorridor.DepartureDone(hide));
        Debug.Log("PASS departure hidden at the top of the climb (#1702 D3): hideShare=" + BlacksiteFlightCorridor.HideShare.ToString("0.00") + " hideFraction=" + hide.ToString("0.0000")
            + " hideAt=" + (18f * hide).ToString("0.00") + "s of an 18 s departure, firstReach=" + firstReach.ToString("0.00000") + " offTop=" + offTop.ToString("0.0000") + "m");
    }
    private static void NativeGroundHeight()
    {
        Box("NativeTerrainProxyOffset", new Vector3(0, .27f, 0), new Vector3(20, .2f, 20)); Physics.SyncTransforms();
        var from = new Vector3(-1, 0, 0); var to = from + Vector3.right * .1f;
        Check(!BlacksitePhysicalStep.ClearSegment(BlacksitePhysicalStep.ProbeTransform, from, to, ~0, null, out _),
            "reproduce native navmesh foot buried 37cm into the physical floor");
        Check(BlacksitePhysicalStep.ClearNavigationSegment(BlacksitePhysicalStep.ProbeTransform, from, to, ~0, null, out _),
            "native height approximation uses the supported body poses");
        Box("RealRack", new Vector3(-.5f, 1.8f, 0), new Vector3(.3f, 3, 3)); Physics.SyncTransforms();
        Check(!BlacksitePhysicalStep.ClearNavigationSegment(BlacksitePhysicalStep.ProbeTransform, from, new Vector3(-.6f,0,0), ~0, null, out _),
            "floor projection still blocks a real rack");
        Clear();
        Box("ApproachFloor", new Vector3(0,-.1f,0), new Vector3(100,.2f,100));
        var mesh = FloorNavigation();
        Box("DoorShell", new Vector3(0,1.5f,0), new Vector3(.4f,3,20)); Physics.SyncTransforms();
        Check(!BlacksiteLandingGeometry.MoonRoute(new Vector3(-20,0,0), new Vector3(20,0,0), ~0, out _),
            "a physical wall beyond the old eight-metre landing audit rejects the whole route");
        var door = new BlacksiteLandingGeometry.RouteCheck(BlacksitePhysicalStep.ProbeTransform, new Vector3(-8,0,0), BlacksiteLandingGeometry.ResolveEntranceApproach(Vector3.zero, ~0), ~0);
        while(!door.Complete) door.Advance();
        Check(door.Success && Mathf.Abs(door.EndPosition.x) <= BlacksiteEntrancePolicy.RouteArrivalRange
            && BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, door.EndPosition, new Vector3(-8,0,0), ~0, out _, out _),
            "entrance approach stops on accessible navigation outside the collision shell and can return");
        Check(!BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, new Vector3(-8,0,0), Vector3.zero, ~0, out _, out _),
            "ordinary walking destinations cannot use the entrance interaction allowance");
        mesh.Remove(); Clear();
    }

    // #874 plan B: Vertigo's main entrance, rebuilt from its offline capture. The anchor stands on
    // one continuous physical floor, 1.6 m past the edge of the baked navigation (Vertigo: 1.57 m,
    // same terrain height), which the previous 1.5 m entrance bind refused by 7 cm on every one of 677 poses.
    // The navigation box ends at x = 0; its eroded edge is measured rather than assumed, and every
    // entrance is placed from that measured edge.
    private static void OffNavEntrance()
    {
        Box("EntranceApronFloor", new Vector3(0, -.1f, 0), new Vector3(60, .2f, 30));
        var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(20, .2f, 30),
            transform = Matrix4x4.TRS(new Vector3(-10, -.1f, 0), Quaternion.identity, Vector3.one), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(new Vector3(-10, 0, 0), new Vector3(24, 10, 34)), Vector3.zero, Quaternion.identity);
        Cleanup.Add(data); var nav = NavMesh.AddNavMeshData(data); Physics.SyncTransforms();
        Check(NavMesh.SamplePosition(new Vector3(6, 0, 0), out var edge, 10f, NavMesh.AllAreas) && edge.position.x < 0f,
            "the off-nav entrance fixture bakes navigation that stops short of the floor's end");
        Vector3 from = new Vector3(-12, 0, 0), entrance = new Vector3(edge.position.x + 1.6f, 0, 0);
        Check(!NavMesh.SamplePosition(entrance, out _, 1.5f, NavMesh.AllAreas),
            "reproduces Vertigo: no navigation inside the old 1.5 m entrance bind");
        var approach = BlacksiteLandingGeometry.ResolveEntranceApproach(entrance, ~0, () => BlacksiteLandingGeometry.ReachableFrom(from, ~0));
        Check(approach.Resolved && approach.PhysicalTail && Mathf.Abs(approach.Nav.x - edge.position.x) < .3f,
            "an entrance 1.6 m past the navigation edge on continuous floor binds the edge with a proven physical tail: " + approach);
        var route = new BlacksiteLandingGeometry.RouteCheck(BlacksitePhysicalStep.ProbeTransform, from, approach, ~0);
        while (!route.Complete) route.Advance();
        Check(route.Success && Vector3.ProjectOnPlane(route.EndPosition - entrance, Vector3.up).magnitude <= BlacksiteEntrancePolicy.RouteArrivalRange,
            "the walking route to the off-nav door arrives inside the entrance's arrival range: " + route.Reason);
        Check(BlacksiteLandingGeometry.MoonRoute(from, entrance, ~0, out var moonWhy),
            "the soldiers' re-target gate accepts the door the landing accepts: " + moonWhy);

        // Past the arrival range from the navigation, the route itself has to walk the tail off it.
        // Inside that range (the 1.6 m door above) arrival is RouteCheck's unchanged rule: a route
        // may stop RouteArrivalRange short of the door on navigation, so the tail proof and every
        // obstacle in it start where that allowance ends.
        Vector3 deep = new Vector3(edge.position.x + 2.8f, 0, 0);
        var deepApproach = BlacksiteLandingGeometry.ResolveEntranceApproach(deep, ~0);
        var deepRoute = new BlacksiteLandingGeometry.RouteCheck(BlacksitePhysicalStep.ProbeTransform, from, deepApproach, ~0);
        while (!deepRoute.Complete) deepRoute.Advance();
        Check(deepApproach.Resolved && deepRoute.Success
            && Vector3.ProjectOnPlane(deepRoute.EndPosition - deep, Vector3.up).magnitude <= BlacksiteEntrancePolicy.RouteArrivalRange
            && !NavMesh.SamplePosition(deepRoute.EndPosition, out _, .6f, NavMesh.AllAreas),
            "a door 2.8 m past the navigation edge is reached by walking the physical tail off the navmesh: " + deepApproach + " / " + deepRoute.Reason);
        // The bound is a bound: navigation further out than it is no approach at all.
        var far = BlacksiteLandingGeometry.ResolveEntranceApproach(new Vector3(edge.position.x + BlacksiteEntrancePolicy.ApproachSearchRadius + .6f, 0, 0), ~0);
        Check(!far.Resolved && far.Verdict.StartsWith("no nav in bound"),
            "navigation past the approach bound is refused as no nav in bound: " + far.Verdict);

        // A raised lip across the tail: the same 0.32 m step rule RouteCheck walks with refuses it,
        // and the refusal names the collider, its layer and the segment.
        var lip = Box("TailLip", new Vector3(edge.position.x + .6f, .25f, 0), new Vector3(.3f, .5f, 30)); Physics.SyncTransforms();
        var lipped = BlacksiteLandingGeometry.ResolveEntranceApproach(deep, ~0);
        Check(!lipped.Resolved && lipped.Verdict.StartsWith("physical tail blocked by TailLip (layer 0"),
            "a raised lip in the doorway tail refuses the approach with the named segment: " + lipped.Verdict);
        // Refused once, before any candidate: the search is complete before its first slice.
        var search = new BlacksiteLandingSearch(lipped, new Vector3(-40, 0, 0), new[] { from }, ~0, FootToDeck, 6);
        for (int slice = 0; slice < 3 && !search.Complete; slice++) search.Advance();
        Check(search.Complete && !search.Found && search.Slices == 0 && search.CandidateCount == 0
            && search.FailureReason == lipped.Refusal,
            "an unresolvable entrance completes the landing search before any candidate with its one reason: " + search.Summary);
        Object.DestroyImmediate(lip);

        // A wall across the tail: the swept body refuses it and the collider is named.
        Box("TailWall", new Vector3(edge.position.x + .6f, 1.5f, 0), new Vector3(.3f, 3f, 30)); Physics.SyncTransforms();
        var walled = BlacksiteLandingGeometry.ResolveEntranceApproach(deep, ~0);
        Check(!walled.Resolved && walled.Verdict.StartsWith("physical tail blocked by TailWall (layer 0"),
            "a wall in the doorway tail refuses the approach with the named segment: " + walled.Verdict);
        var walledRoute = new BlacksiteLandingGeometry.RouteCheck(BlacksitePhysicalStep.ProbeTransform, from, walled, ~0);
        Check(walledRoute.Complete && !walledRoute.Success && walledRoute.Reason.Contains("TailWall"),
            "a route to that door is refused in its constructor, before a single physical sample: " + walledRoute.Reason);
        Debug.Log("PASS off-nav entrance approach (#874 plan B): 1.6 m door [" + approach + "]; 2.8 m door [" + deepApproach
            + "]; lip [" + lipped.Verdict + "]; wall [" + walled.Verdict + "]; search [" + search.Summary + "]");
        nav.Remove(); Clear();
    }

    // #1305 (R3/D3): a hover needs one fact - a supported outside-navigation foot with a proven walk
    // to the entrance and room to step off - anywhere on the connected outside navmesh, and prefers
    // a foot with a clear corridor. Four synthetic moons where ground is impossible (no hull-sized
    // apron) and that fact is the only answer.
    private static void LandingJudgeRows()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        FarFootHover(); NarrowFootHover(); ClearFootPreferred(); ObstructedLastResort();
    }
    private static readonly Vector3 SyntheticCrewShip = new Vector3(-1000f, 0f, 0f);
    private static NavMeshDataInstance StripNavigation(Vector3 center, Vector3 size)
    {
        var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = size,
            transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(center, size + new Vector3(4f, 10f, 4f)), Vector3.zero, Quaternion.identity);
        Cleanup.Add(data); return NavMesh.AddNavMeshData(data);
    }
    private static BlacksiteLandingSearch SyntheticSearch(Vector3 door, Vector3[] nodes, string row, out BlacksiteEntranceApproach entrance)
    {
        entrance = BlacksiteLandingGeometry.ResolveEntranceApproach(door, ~0, () => BlacksiteLandingGeometry.OutsideReach(nodes, door, ~0));
        Check(entrance.Resolved, row + ": the entrance resolves: " + entrance);
        var search = new BlacksiteLandingSearch(entrance, SyntheticCrewShip, nodes, ~0, FootToDeck, 6);
        // A bound, not a budget: a search that never completes fails here rather than hanging the run.
        for (int slice = 0; !search.Complete; slice++)
        {
            if (slice >= 50000) throw new Exception(row + ": the landing search did not complete in " + slice + " slices: " + search.Progress + ", " + search.Summary);
            search.Advance();
        }
        Check(search.Found && search.Plan.Hover, row + ": ground is impossible, so the search seals a hover plan: "
            + (search.Found ? "ground plan at " + search.Plan.Origin.ToString("F2") : search.FailureReason) + ", " + search.Summary);
        Check(search.Plan.Egress != null && search.Plan.Egress.Length == 6, row + ": the plan carries one egress slot per member: " + (search.Plan.Egress?.Length ?? 0));
        Check(BlacksiteShipNavigation.TryDropToStaging(search.Plan.Foot, search.Plan.Exit, ~0, out var stepWhy),
            row + ": the rope foot steps off to the plan's staging point: " + stepWhy);
        Check(BlacksiteLandingJudgeChecks.ProveRetainedRoute(search.Plan, entrance, ~0, out var routeWhy),
            row + ": the plan's route walks from the staging point to the entrance and back: " + routeWhy);
        return search;
    }
    // H1 'far foot': a 3 m strip whose first 170 m from the entrance lie under a roof 2.6 m up (the
    // rope column from every foot there hits it) and open sky beyond. The answer is past the 150 m
    // ground seed limit, past any near-entrance seed ring and past the twelfth foot.
    private static void FarFootHover()
    {
        const float z = 400f, roofEnd = 170f;
        Box("FarFootStrip", new Vector3(105f, -.1f, z), new Vector3(214f, .2f, 3f));
        Box("FarFootRoof", new Vector3((roofEnd - 2f) * .5f, 2.8f, z), new Vector3(roofEnd + 2f, .4f, 4f));
        var nav = StripNavigation(new Vector3(105f, -.1f, z), new Vector3(214f, .2f, 3f)); Physics.SyncTransforms();
        Vector3 door = new Vector3(0f, 0f, z);
        var nodes = new Vector3[8];
        for (int i = 0; i < nodes.Length; i++) nodes[i] = new Vector3(25f * (i + 1), 0f, z);
        var search = SyntheticSearch(door, nodes, "H1 far foot", out _);
        float reach = Vector3.ProjectOnPlane(search.Plan.Foot - door, Vector3.up).magnitude;
        Check(reach > 150f, "H1 far foot: the rope foot is the first one past the roof, more than 150 m from the entrance: " + reach.ToString("0.0") + " m at " + search.Plan.Foot.ToString("F2"));
        Debug.Log("PASS landing judge H1 far foot (#1305): foot=" + search.Plan.Foot.ToString("F2") + " reach=" + reach.ToString("0.0") + "m corridor="
            + (search.Plan.CorridorClear ? "clear" : "obstructed") + " slices=" + search.Slices + " " + search.Summary);
        nav.Remove(); Clear();
    }
    // H2 'narrow foot': the only open-sky ground is a 1.4 m walkway between 2.5 m walls, where the
    // six-slot egress fan cannot fit. The fan is best effort: the plan still seals, with one standable
    // slot per member the squad walks to from the foot.
    private static void NarrowFootHover()
    {
        const float z = -400f, width = 1.4f;
        Box("NarrowWalkway", new Vector3(20f, -.1f, z), new Vector3(42f, .2f, width));
        foreach (float side in new[] { -1f, 1f })
            Box("WalkwayWall", new Vector3(20f, 1.25f, z + side * (width * .5f + .15f)), new Vector3(42f, 2.5f, .3f));
        var nav = StripNavigation(new Vector3(20f, -.1f, z), new Vector3(42f, .2f, width)); Physics.SyncTransforms();
        Vector3 door = new Vector3(0f, 0f, z);
        var search = SyntheticSearch(door, new[] { new Vector3(15f, 0f, z), new Vector3(35f, 0f, z) }, "H2 narrow foot", out _);
        var plan = search.Plan;
        Check(!BlacksiteShipNavigation.TryEgressSlots(plan.Rotation, plan.Exit, 6, ~0, out _, out var fanWhy),
            "H2 narrow foot: the walkway really refuses the six-slot egress fan at the plan's step-off (the row's premise)");
        for (int i = 0; i < plan.Egress.Length; i++)
            Check(BlacksiteLandingGeometry.WalkRoute(BlacksitePhysicalStep.ProbeTransform, plan.Foot, plan.Egress[i], ~0, out _, out var slotWhy),
                "H2 narrow foot: member " + i + " walks from the rope foot to egress slot " + plan.Egress[i].ToString("F2") + ": " + slotWhy);
        Debug.Log("PASS landing judge H2 narrow foot (#1305): foot=" + plan.Foot.ToString("F2") + " fan refused [" + fanWhy + "] egress=["
            + string.Join(" ", Array.ConvertAll(plan.Egress, e => e.ToString("F2"))) + "] slices=" + search.Slices + " " + search.Summary);
        nav.Remove(); Clear();
    }
    // A slab 40 m up: above the 32 m ground-seed probe and every rope pose's hull top (24 m at the
    // 18 m rope), below the 35.5 m a descent column needs from the lowest pose. It refuses the column
    // of every pose whose deck footprint reaches under it. The hull's front edge is 0.05 m from its
    // rope foot, so it refuses every pose over a foot under the slab.
    private static void CorridorSlab(string name, float fromX, float toX, float z) =>
        Box(name, new Vector3((fromX + toX) * .5f, 40.5f, z), new Vector3(toX - fromX, 1f, 80f));
    private static string Corridor(BlacksiteLandingSearch search) =>
        "foot=" + search.Plan.Foot.ToString("F2") + " corridor=" + (search.Plan.CorridorClear ? "clear" : "obstructed") + " altitude=" + search.Plan.Access.Altitude;
    // H3 'clear foot preferred': the slab covers the strip's first 21 m, so the feet nearest the
    // entrance complete their chain only obstructed. The plan must be the first foot past the slab,
    // flown at the altitude Clear proves. It fails when the first complete foot is the plan.
    private static void ClearFootPreferred()
    {
        const float z = 800f, slabEnd = 21f;
        Box("PreferredStrip", new Vector3(29f, -.1f, z), new Vector3(62f, .2f, 3f));
        CorridorSlab("PreferredSlab", -40f, slabEnd, z);
        var nav = StripNavigation(new Vector3(29f, -.1f, z), new Vector3(62f, .2f, 3f)); Physics.SyncTransforms();
        Vector3 door = new Vector3(0f, 0f, z);
        var search = SyntheticSearch(door, new[] { new Vector3(15f, 0f, z), new Vector3(40f, 0f, z) }, "H3 clear foot preferred", out _);
        var plan = search.Plan;
        bool clear = BlacksiteFlightCorridor.Clear(plan.Origin, plan.Rotation, ~0, null, out float proven, out string why);
        string seen = Corridor(search) + " proven=" + (clear ? proven.ToString() : why);
        Check(plan.CorridorClear && clear && proven == plan.Access.Altitude && plan.Foot.x > slabEnd,
            "H3 clear foot preferred: the plan is the first foot past the slab, at the altitude Clear proves: " + seen);
        Debug.Log("PASS landing judge H3 clear foot preferred (#1305): " + seen + " slices=" + search.Slices + " " + search.Summary);
        nav.Remove(); Clear();
    }
    // H4 'obstructed last resort': the slab covers the whole strip, so no foot has a clear corridor.
    // The plan must still be the nearest complete foot - the one sealed with the slab removed -
    // flagged obstructed at MaxAltitude. It fails when no clear corridor means no plan, or when the
    // last resort claims a clear corridor.
    private static void ObstructedLastResort()
    {
        const float z = -800f;
        Box("LastResortStrip", new Vector3(12f, -.1f, z), new Vector3(28f, .2f, 3f));
        var nav = StripNavigation(new Vector3(12f, -.1f, z), new Vector3(28f, .2f, 3f)); Physics.SyncTransforms();
        Vector3 door = new Vector3(0f, 0f, z);
        var nodes = new[] { new Vector3(10f, 0f, z), new Vector3(20f, 0f, z) };
        Vector3 nearest = SyntheticSearch(door, nodes, "H4 obstructed last resort, open sky", out _).Plan.Foot;
        CorridorSlab("LastResortSlab", -40f, 64f, z); Physics.SyncTransforms();
        var search = SyntheticSearch(door, nodes, "H4 obstructed last resort", out _);
        var plan = search.Plan;
        bool clear = BlacksiteFlightCorridor.Clear(plan.Origin, plan.Rotation, ~0, null, out _, out string why);
        string seen = Corridor(search) + " nearest=" + nearest.ToString("F2") + " refused=[" + why + "]";
        Check(!plan.CorridorClear && !clear && plan.Access.Altitude == BlacksiteFlightCorridor.MaxAltitude && Vector3.Distance(plan.Foot, nearest) < .01f,
            "H4 obstructed last resort: with no clear corridor the plan is the nearest complete foot, obstructed at MaxAltitude: " + seen);
        Debug.Log("PASS landing judge H4 obstructed last resort (#1305): " + seen + " slices=" + search.Slices + " " + search.Summary);
        nav.Remove(); Clear();
    }

    private static void GroundNavigationTolerance()
    {
        foreach (var test in new[] {
            (name:"MoonGround", navHeight:.18f, area:0, accepted:true),
            (name:"MoonGround", navHeight:.45f, area:0, accepted:false),
            (name:"BlacksiteShipFloorFixture", navHeight:.18f, area:BlacksiteShipNavigation.DeckArea, accepted:false),
            (name:"BlacksiteShipFloorFixture", navHeight:0f, area:0, accepted:false),
            (name:"BlacksiteShipFloorFixture", navHeight:0f, area:BlacksiteShipNavigation.DeckArea, accepted:true) })
        {
            var floor = Box(test.name, new Vector3(0, -.1f, 0), new Vector3(20, .2f, 20));
            bool shipFloor = test.name.StartsWith("BlacksiteShip");
            if (shipFloor) BlacksiteBoardingGeometry.Apply(floor.transform);
            floor.name = "RenamedSurface";
            var parent = new GameObject("NetworkScene"); Cleanup.Add(parent);
            floor.transform.SetParent(parent.transform, true);
            Check(BlacksiteShipNavigation.IsShipFloor(floor.GetComponent<Collider>()) == shipFloor, "floor identity survives renaming and scene parenting");
            var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource {
                shape = NavMeshBuildSourceShape.Box, size = new Vector3(20, .2f, 20),
                transform = Matrix4x4.TRS(new Vector3(0, test.navHeight - .1f, 0), Quaternion.identity, Vector3.one), area = test.area } };
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(Vector3.zero, new Vector3(24, 5, 24)), Vector3.zero, Quaternion.identity);
            Cleanup.Add(data); var nav = NavMesh.AddNavMeshData(data); Physics.SyncTransforms();
            bool valid = BlacksiteLandingGeometry.TryFloorNav(Vector3.zero, ~0, out var physical);
            Check(valid == test.accepted, "bounded navigation approximation: " + test.name + " height=" + test.navHeight + " area=" + test.area + " accepted=" + valid);
            if (valid) Check(Mathf.Abs(physical.y) < .01f, "the retained point stays on the physical floor");
            Object.DestroyImmediate(floor); Physics.SyncTransforms();
            Check(!BlacksiteLandingGeometry.TryFloorNav(Vector3.zero, ~0, out _), "navigation alone cannot replace absent physical ground");
            nav.Remove(); Clear();
        }
    }
    private static void ShotgunAndQueue()
    {
        Check(!BlacksiteShotgunTrace.DedicatedFallback(true,true), "host cannot apply an additional adapter hit");
        Check(!BlacksiteShotgunTrace.DedicatedFallback(false,true), "observer cannot apply fallback damage");
        Check(BlacksiteShotgunTrace.DedicatedFallback(true,false), "dedicated fallback is explicit");
        var first = Box("SoldierBody",new Vector3(0,1,5),new Vector3(1,2,1),19);
        var second = Box("SoldierHead",new Vector3(0,1.8f,5),new Vector3(.7f,.7f,.7f),19); Physics.SyncTransforms();
        int calls = 0, health = 4;
        BlacksiteShotgunTrace.Visit(new Vector3(0,1,0), Vector3.forward, 1, c => 1, (c,f) => { calls++; health -= f; });
        Check(calls == 1 && health == 1, "multiple colliders yield one range-correct hit, 4 HP to 1 HP");
        var wall = Box("Wall",new Vector3(0,1,2),new Vector3(10,4,.5f)); Physics.SyncTransforms(); calls=0;
        BlacksiteShotgunTrace.Visit(new Vector3(0,1,0),Vector3.forward,1,c=>1,(c,f)=>calls++);
        Check(calls == 0, "fallback cannot shoot through obstruction"); Clear();
        var queue = new BlacksitePassageQueue(); Check(queue.Request(1,0), "first member owns passage");
        Check(!queue.Request(2,.1f), "second member waits"); queue.Advance(1,.5f); Check(queue.Request(1,.6f), "cleared member keeps walking");
        Check(!queue.Request(2,.6f), "next member keeps headway behind the cleared member");
        Check(queue.Request(2,.5f+BlacksitePassageQueue.HeadwaySeconds), "next member proceeds after headway"); queue.Release(1); queue.Release(2);
        Check(queue.Request(3,3f), "dead/missing requester expires without locking passage");
        var failing = new BlacksitePassageQueue(); Check(failing.Request(7,0), "owner admitted"); failing.Release(7); Check(failing.Request(8,.1f), "a failed owner frees the doorway without headway");
    }
    // #871: the ground behind the sill can sit well below the plate, and a seam can present an
    // unsupported face over a supported deck.
    private static void DoorwayStalls()
    {
        Box("PlateDeck", new Vector3(0, -.1f, 1), new Vector3(6, .2f, 16));
        var half = Box("GroundHalf", new Vector3(0, -.6f, 12), new Vector3(6, .2f, 6));
        // A thin steeply-faced seam over the plate: its upper face is unsupported, the deck below is not.
        var seam = Box("CatwalkSeam", new Vector3(0, -.14f, 3), new Vector3(3, .06f, .5f));
        seam.transform.rotation = Quaternion.Euler(55, 0, 0);
        var walker = new GameObject("SeamWalker"); Cleanup.Add(walker); Physics.SyncTransforms();
        walker.transform.position = new Vector3(0, 0, 2.92f);
        Check(BlacksitePhysicalStep.TryStep(walker.transform, new Vector3(0, 0, 6), .15f, ~0, null, out var seamNext, out var seamWhy),
            "a seam's unsupported face does not hide the supported deck beneath it: " + seamWhy.Describe());
        Check(Mathf.Abs(seamNext.y) < .02f, "the step stays on the deck rather than the seam face: y=" + seamNext.y);
        walker.transform.position = new Vector3(0, 0, 9.05f);
        Check(!BlacksitePhysicalStep.TryStep(walker.transform, new Vector3(0, 0, 12), .15f, ~0, null, out _, out var halfWhy),
            "ground half a metre below the plate is not stepped onto");
        Check(halfWhy.Reason != null && halfWhy.Reason.Contains("0.50") && halfWhy.Blocker == half.GetComponent<BoxCollider>(),
            "the refusal names the drop and the collider: " + halfWhy.Describe());
        Object.DestroyImmediate(half);
        Box("GroundDeep", new Vector3(0, -1.6f, 12), new Vector3(6, .2f, 6)); Physics.SyncTransforms();
        Check(!BlacksitePhysicalStep.TryStep(walker.transform, new Vector3(0, 0, 12), .15f, ~0, null, out _, out var deepWhy)
            && deepWhy.Reason != null && deepWhy.Reason.Contains("no supported ground"),
            "ground 1.5m below the plate is out of reach, not a silent refusal: " + deepWhy.Describe());
        Clear();
    }
    // #873: the prefab numbers the gear solver and the ladder route are built on, checked against
    // the shipped bundle, plus the physical answer to whether either ladder foot sits under the plate.
    private static void BundleBounds(GameObject prefab)
    {
        var ship = Object.Instantiate(prefab); ship.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); Physics.SyncTransforms();
        var renderers = new Dictionary<string, Bounds>();
        foreach (var r in ship.GetComponentsInChildren<Renderer>(true)) if (!renderers.ContainsKey(r.name)) renderers[r.name] = r.bounds;
        foreach (var foot in BlacksiteLandingGearPolicy.Feet)
        {
            string name = foot.Name == "FL" ? "ThrusterFrontLeft" : foot.Name == "FR" ? "ThrusterFrontRight" : foot.Name == "BL" ? "ThrusterBackLeft" : "ThrusterBackRight";
            Check(renderers.TryGetValue(name, out var pod), "bundle carries " + name);
            Debug.Log("bundle bounds " + name + ": center=" + pod.center.ToString("F2") + " extents=" + pod.extents.ToString("F2") + " (policy foot " + foot.Name + " " + foot.X + ", " + foot.Z + ")");
            var mesh = System.Array.Find(ship.GetComponentsInChildren<MeshFilter>(true), m => m.name == name);
            float lowest = float.PositiveInfinity; Vector3 tip = default;
            foreach (var v in mesh.sharedMesh.vertices) { var point = ship.transform.InverseTransformPoint(mesh.transform.TransformPoint(v)); if (point.y < lowest) { lowest = point.y; tip = point; } }
            Check(Mathf.Abs(tip.x - foot.X) < .01f && Mathf.Abs(tip.z - foot.Z) < .01f, "foot matches transformed mesh minimum: " + tip);
        }
        for (int i = 0; i < BlacksiteLandingGearPolicy.Ladders.Length; i++)
        {
            var ladder = BlacksiteLandingGearPolicy.Ladders[i]; string name = i == 0 ? "LadderShort" : "LadderShort (1)";
            Check(renderers.TryGetValue(name, out var rungs), "bundle carries " + name);
            Debug.Log("bundle bounds " + name + ": center=" + rungs.center.ToString("F2") + " min=" + rungs.min.ToString("F2") + " max=" + rungs.max.ToString("F2") + " (policy ladder " + ladder.Side + " " + ladder.X + ", " + ladder.Z + ")");
            Check(Mathf.Abs(rungs.center.x - ladder.X) < .05f && Mathf.Abs(rungs.center.z - ladder.Z) < .05f, "ladder " + ladder.Side + " matches the rung centre on the bundle: " + rungs.center);
            Check(Mathf.Abs(rungs.min.y + 1.6f) < .05f && Mathf.Abs(rungs.max.y - .76f) < .05f, "ladder " + ladder.Side + " spans the rung heights on the bundle: " + rungs.min.y + ".." + rungs.max.y);
        }
        Check(renderers.TryGetValue("CatwalkShip", out var catwalk), "bundle carries CatwalkShip");
        Debug.Log("bundle bounds CatwalkShip: center=" + catwalk.center.ToString("F2") + " extents=" + catwalk.extents.ToString("F2") + " top=" + catwalk.max.y.ToString("F2") + " underside=" + catwalk.min.y.ToString("F2"));
        Check(Mathf.Abs(catwalk.max.y - BlacksiteLandingGearPolicy.CatwalkTop) < .05f && Mathf.Abs(catwalk.min.y - BlacksiteLandingGearPolicy.CatwalkUnderside) < .05f, "catwalk plate top/underside match the policy: " + catwalk.min.y + ".." + catwalk.max.y);
        Check(Mathf.Abs(catwalk.extents.x - BlacksiteLandingGearPolicy.CatwalkHalfWidth) < .05f && Mathf.Abs(catwalk.extents.z - BlacksiteLandingGearPolicy.CatwalkHalfLength) < .05f, "catwalk plate extents match the policy: " + catwalk.extents);
        // Which ladder feet the plate hangs over, physically: the port rungs sit 1.6 m inboard of the edge.
        for (int i = 0; i < BlacksiteLandingGearPolicy.Ladders.Length; i++)
        {
            var ladder = BlacksiteLandingGearPolicy.Ladders[i];
            Vector3 mount = new Vector3(ladder.X + ladder.Outward * BlacksiteLandingGearPolicy.LadderMountOut, -FootToDeck, ladder.Z);
            bool mountCovered = BlacksiteBoardingGeometry.ShipSurfaceAbove(ship.transform, mount, ~0, out var mountCover);
            bool mountFree = BlacksitePhysicalStep.CanOccupy(BlacksitePhysicalStep.ProbeTransform, mount, ~0, out var mountBlocker);
            Debug.Log("ladder " + ladder.Side + " cutout finding: mount=" + mount.ToString("F2") + " surfaceAbove=" + (mountCovered ? mountCover : "none") + " occupiable=" + mountFree + (mountBlocker != null ? " blockedBy=" + mountBlocker.name : string.Empty));
        }
        Object.DestroyImmediate(ship); Physics.SyncTransforms();
    }
    private static void ShipPassage()
    {
        var args=Environment.GetCommandLineArgs(); string path=args[Array.IndexOf(args,"-blacksiteBundlePath")+1];
        // #1206: the bundle Run() loaded is borrowed, not owned; unloading it here was what left the
        // rappel checks after ShipPassage with a destroyed bundle.
        var loaded=System.Linq.Enumerable.FirstOrDefault(AssetBundle.GetAllLoadedAssetBundles(), b => b.Contains("BlacksiteShip"));
        var bundle=loaded ?? AssetBundle.LoadFromFile(path); Check(bundle!=null,"actual sidecar loaded");
        GameObject prefab=null; foreach(var item in bundle.LoadAllAssets<GameObject>()) if(item.name=="BlacksiteShip")prefab=item;
        BundleBounds(prefab);
        foreach(var (slope,footToDeck) in new[]{(0f,FootToDeck),(6f,FootToDeck),(8f,FootToDeck)})
        {
            var moon=Box("MoonGround",new Vector3(0,-.1f,0),new Vector3(100,.2f,100));moon.transform.rotation=Quaternion.Euler(slope,0,0);Physics.SyncTransforms();
            // A pitched fixture is taken broadside: six degrees along the wheelbase would spread the feet past the rule.
            var rotation=footToDeck==3f?Quaternion.Euler(0,292,0):slope>0?Quaternion.Euler(0,90,0):Quaternion.identity;
            Vector3 origin; string supportWhy;
            bool supported = slope > 0f ? BlacksiteLandingGeometry.TryGroundPlacement(Vector3.zero, rotation, ~0, footToDeck, out origin, out rotation, out supportWhy)
                : BlacksiteLandingGeometry.TrySupport(Vector3.zero, rotation, ~0, footToDeck, out origin, out supportWhy);
            Check(supported,"actual fixture supported slope="+slope+" footToDeck="+footToDeck+": "+supportWhy);
            // The moon navmesh as the landed hull leaves it: carved under the hull footprint.
            var moonNav=FloorNavigation(slope,(origin,rotation));
            Check(BlacksiteBoardingGeometry.TryAccess(origin,rotation,~0,footToDeck,out var searchAccess,out _,out var searchWhy),"search access for slope="+slope+": "+searchWhy);
            var ship=Object.Instantiate(prefab);Cleanup.Add(ship);ship.transform.SetPositionAndRotation(origin,rotation);BlacksiteBoardingGeometry.Apply(ship.transform);
            var plate=ship.transform.Find(BlacksiteBoardingGeometry.LegacyPlateName);Check(plate==null || !plate.gameObject.activeSelf,"legacy access plate never appears");
            Physics.SyncTransforms();
            // The landed hull re-proves its access with its own colliders present, as touchdown does.
            Check(BlacksiteBoardingGeometry.TryAccess(origin,rotation,~0,footToDeck,out var access,out var exit,out var accessWhy,ship.transform),"landed access for slope="+slope+": "+accessWhy);
            Check(access.LadderMountLocal.y >= BlacksiteLandingGearPolicy.LowestRung - .05f, "climb begins on real rungs, never in air");
            Debug.Log("landed access slope="+slope+" footToDeck="+footToDeck+": ladder="+access.LadderSide+" (search picked "+searchAccess.LadderSide+"), drop="+access.DropHeight.ToString("F2")+"m, mount="+access.LadderMountLocal.ToString("F2"));
            HullBlockers(ship,access);
            Transform door=null;foreach(var t in ship.GetComponentsInChildren<Transform>(true))if(t.name=="AnimatedShipDoor")door=t;
            foreach(var c in door.GetComponentsInChildren<Collider>(true))c.enabled=false;
            Physics.SyncTransforms();var data=BlacksiteShipNavigation.Build(ship.transform,door);Cleanup.Add(data);var shipNav=NavMesh.AddNavMeshData(data);
            Vector3 landing=ship.transform.TransformPoint(access.DropLandingLocal),mount=ship.transform.TransformPoint(access.LadderMountLocal),top=ship.transform.TransformPoint(access.LadderTopLocal);
            Check(NavMesh.SamplePosition(ship.transform.Find("BoardingPoint").position,out var deckHit,.4f,BlacksiteShipNavigation.DeckAreaMask),"boarding point on the deck area");
            // Link width survey: which one-way widths connect at all, so the shipped constant is the widest that does.
            bool surveyLip=NavMesh.SamplePosition(ship.transform.TransformPoint(BlacksiteShipNavigation.DropLinkStart),out var lipStart,1.2f,BlacksiteShipNavigation.DeckAreaMask);
            bool surveyTop=NavMesh.SamplePosition(top,out var topNav,.8f,BlacksiteShipNavigation.DeckAreaMask);
            Check(surveyLip && surveyTop,"link ends sample onto the deck area: lip="+surveyLip+" top="+surveyTop);
            string survey="";
            foreach(float width in new[]{1.2f,.6f,.3f,0f})
            {
                var dropProbe=BlacksiteShipNavigation.AddOneWayLink(lipStart.position,landing,width);var dropPath=new NavMeshPath();
                bool dropOk=NavMesh.CalculatePath(deckHit.position,landing,NavMesh.AllAreas,dropPath) && dropPath.status==NavMeshPathStatus.PathComplete;dropProbe.Remove();
                var ladderProbe=BlacksiteShipNavigation.AddOneWayLink(mount,topNav.position,width);var ladderPath=new NavMeshPath();
                bool ladderOk=NavMesh.CalculatePath(mount,deckHit.position,NavMesh.AllAreas,ladderPath) && ladderPath.status==NavMeshPathStatus.PathComplete;ladderProbe.Remove();
                survey+=" width "+width+": drop="+dropOk+" ladder="+ladderOk+";";
            }
            Debug.Log("link width survey slope="+slope+" footToDeck="+footToDeck+":"+survey+" shipped drop="+BlacksiteShipNavigation.DropLinkWidth+" ladder="+BlacksiteShipNavigation.LadderLinkWidth);
            var links=BlacksiteShipNavigation.ConnectAccess(ship.transform,landing,mount,access.LadderTopLocal);
            Debug.Log("moon access links="+links.Count+" (drop="+(links.Count>0?1:0)+", ladders="+Mathf.Max(0,links.Count-1)+") slope="+slope+" footToDeck="+footToDeck);
            Check(links.Count==2,"drop and ladder links both attach: "+links.Count);
            Check(BlacksiteLandingGeometry.Ground(top,.6f,~0,null,out var topFloor) && BlacksiteShipNavigation.IsShipFloor(topFloor.collider),"the ladder top stands on the ship floor");
            var down=new NavMeshPath();bool downOk=NavMesh.CalculatePath(deckHit.position,landing,NavMesh.AllAreas,down) && down.status==NavMeshPathStatus.PathComplete;
            if(!downOk)
            {
                // Diagnose which part of the drop link fails before asserting.
                Vector3 near=ship.transform.TransformPoint(BlacksiteBoardingGeometry.Lip+new Vector3(0,0,-.35f));
                bool lipSampled=NavMesh.SamplePosition(near,out var lipHit,1.2f,BlacksiteShipNavigation.DeckAreaMask);
                bool landingSampled=NavMesh.SamplePosition(landing,out var landHit,.5f,NavMesh.AllAreas);
                var toLip=new NavMeshPath();bool lipReach=lipSampled && NavMesh.CalculatePath(deckHit.position,lipHit.position,NavMesh.AllAreas,toLip) && toLip.status==NavMeshPathStatus.PathComplete;
                Debug.Log("drop link diagnosis: status="+down.status+" corners="+down.corners.Length+" lipSampled="+lipSampled+(lipSampled?" lip="+lipHit.position.ToString("F2"):"")+" landingSampled="+landingSampled+(landingSampled?" landingNav="+landHit.position.ToString("F2"):"")+" deckToLip="+lipReach+" landing="+landing.ToString("F2")+" deckHit="+deckHit.position.ToString("F2"));
            }
            Check(downOk,"deck area links down to the drop landing");
            var up=new NavMeshPath();Check(NavMesh.CalculatePath(mount,deckHit.position,NavMesh.AllAreas,up) && up.status==NavMeshPathStatus.PathComplete,"the ladder mount links up to the deck area");
            var back=new NavMeshPath();NavMesh.CalculatePath(landing,deckHit.position,NavMesh.AllAreas,back);bool viaLadder=false;
            foreach(var corner in back.corners)if(Vector3.Distance(corner,mount)<1.2f)viaLadder=true;
            Check(back.status==NavMeshPathStatus.PathComplete && viaLadder,"the return from the landing routes through the ladder mount, never back up the lip: corners="+back.corners.Length);
            Check(BlacksiteShipNavigation.TryEgressSlots(ship.transform,exit,6,~0,out var destinations,out var why),"six ground staging slots: "+why);
            Debug.Log("PASS actual ship deck links: drop down, ladder up, slope="+slope+", footToDeck="+footToDeck);foreach(var link in links)link.Remove();shipNav.Remove();moonNav.Remove();Clear();
        }
        if(loaded==null) bundle.Unload(true);
    }
    // #872: the hull blocker specs must cover every front railing remnant (BoardingRailSide) on the
    // actual bundle and none of them may carve the aisle corridor. #873: every box sits below the
    // deck plate and around the moon ground, so the deck stays navigable and the moon mesh under the hull is carved.
    private static void HullBlockers(GameObject ship, BlacksiteLandingAccess access)
    {
        Transform closet=null;foreach(var t in ship.GetComponentsInChildren<Transform>(true))if(t.name=="StorageCloset")closet=t;
        Physics.SyncTransforms();
        var notes=new List<string>();var specs=BlacksiteHullBlockers.Specs(ship.transform,closet,notes);
        foreach(var note in notes)Debug.Log("hull blocker note: "+note);
        int rails=0;
        foreach(var collider in ship.GetComponentsInChildren<Collider>(true))
        {
            if(collider.name!="BoardingRailSide")continue;rails++;
            Bounds local=BlacksiteHullBlockers.LocalBounds(ship.transform,collider);
            bool covered=false;
            foreach(var spec in specs)
                if(spec.LocalBounds.Contains(new Vector3(local.center.x,BlacksiteHullBlockers.BlockerCentreY,local.center.z)) && spec.Size.x>=local.size.x && spec.Size.z>=local.size.z)covered=true;
            Check(covered,"hull blockers cover BoardingRailSide at local "+local.center+" size "+local.size);
        }
        Debug.Log("BoardingRailSide colliders on the bundle: "+rails+"; hull blocker specs: "+specs.Count);
        foreach(var spec in specs)
            if(spec.Label!="Closet")Check(!BlacksiteHullBlockers.IntersectsAisle(spec.LocalBounds),"hull blocker "+spec.Label+" stays clear of the aisle corridor: center="+spec.Center+", size="+spec.Size);
        Check(specs.Count>=BlacksiteHullBlockers.Fixed.Length,"every fixed hull blocker is listed");
        // #872: the full-footprint carve. The side boxes reach the beam but must leave the boarding
        // opening (|x| < 2.1 beyond z 11.1) uncarved, and InsideFootprint must agree with the boxes.
        foreach(var spec in BlacksiteHullBlockers.Fixed)
        {
            Bounds box=spec.LocalBounds;
            Check(!(box.min.x<BlacksiteHullBlockers.OpeningHalfWidth-1e-3f&&box.max.x>-BlacksiteHullBlockers.OpeningHalfWidth+1e-3f&&box.max.z>BlacksiteHullBlockers.OpeningZ+1e-3f),
                "fixed hull blocker "+spec.Label+" leaves the boarding opening clear: center="+spec.Center+", size="+spec.Size);
            Check(Mathf.Abs(box.min.x)<=BlacksiteHullBlockers.FootprintHalfWidth+1e-3f&&Mathf.Abs(box.max.x)<=BlacksiteHullBlockers.FootprintHalfWidth+1e-3f
                &&Mathf.Abs(box.min.z)<=BlacksiteHullBlockers.FootprintHalfLength+1e-3f&&Mathf.Abs(box.max.z)<=BlacksiteHullBlockers.FootprintHalfLength+1e-3f,
                "fixed hull blocker "+spec.Label+" stays inside the hull footprint: center="+spec.Center+", size="+spec.Size);
            // #873: below the plate, around the moon ground, under every deck point the routes use.
            Check(box.max.y<=BlacksiteHullBlockers.BlockerTopY+1e-3f && box.min.y<=-(BlacksiteLandingGeometry.MaximumRelief+.5f),"fixed hull blocker "+spec.Label+" spans y "+box.min.y+".."+box.max.y+" below the deck plate and past the relief limit");
            Check(box.max.y<access.LadderTopLocal.y && box.max.y<BlacksiteBoardingGeometry.Lip.y,"fixed hull blocker "+spec.Label+" lies below the ladder top and the lip");
            if(spec.Label=="HullPort"||spec.Label=="HullStarboard")Check(access.DropLandingLocal.y>box.min.y && access.DropLandingLocal.y<box.max.y,"the moon ground at the drop landing (y="+access.DropLandingLocal.y+") lies inside the "+spec.Label+" box y-range "+box.min.y+".."+box.max.y);
        }
        Check(BlacksiteLandingGearPolicy.CatwalkTop>BlacksiteHullBlockers.BlockerTopY+.2f,"the deck plate top sits clear above the blocker tops");
        Check(BlacksiteHullBlockers.InsideFootprint(Vector3.zero,0f),"InsideFootprint accepts the ship centre");
        Check(BlacksiteHullBlockers.InsideFootprint(new Vector3(6.5f,0,-12f),0f),"InsideFootprint accepts the aft beam where the rails blocked members");
        Check(!BlacksiteHullBlockers.InsideFootprint(new Vector3(6.5f,0,-13f),0f),"InsideFootprint rejects a point aft of the stern carve");
        Check(!BlacksiteHullBlockers.InsideFootprint(new Vector3(7f,0,0),0f),"InsideFootprint rejects a point outboard of the beam");
        Check(!BlacksiteHullBlockers.InsideFootprint(new Vector3(-14.4f,0,-3f),BlacksiteHullBlockers.GuardClearance),"a guard patrol point 14 m off the beam clears the padded footprint");
        Check(BlacksiteHullBlockers.InsideFootprint(new Vector3(0,0,14f),BlacksiteHullBlockers.GuardClearance),"a guard patrol point 14 m off the bow is rejected by the padded footprint");
        Check(!BlacksiteHullBlockers.InsideFootprint(access.LadderMountLocal,.45f),"the ladder mount sits outboard of the carve plus the agent radius: "+access.LadderMountLocal);
    }
}
