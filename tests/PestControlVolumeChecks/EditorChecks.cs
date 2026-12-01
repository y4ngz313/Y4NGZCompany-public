using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Contracts.PestControl;

/// <summary>Exercises the production cage-site checks against native Unity colliders and baked navigation.</summary>
public static class PestControlVolumeChecks
{
    private const float FootprintMeters = 4f;
    private const float TopMeters = 4.2f;
    private const int VanillaMask = (1 << 0) | (1 << 8) | (1 << 11);
    private const int StandMask = VanillaMask | (1 << 28);
    private static readonly Vector3 Center = Vector3.zero;
    private static readonly Vector3 Entrance = new Vector3(0f, 0f, 12f);
    private static readonly List<UnityEngine.Object> Objects = new List<UnityEngine.Object>();
    private static readonly List<string> Results = new List<string>();
    private static int Failed;

    /// <summary>Runs each isolated row, writes its result and exits the batch editor.</summary>
    public static void Run()
    {
        Results.Clear();
        Failed = 0;
        // Railing is deliberately absent: the production mask must add layer 28 itself.
        StartOfRound.Instance = new StartOfRound { collidersAndRoomMaskAndDefault = VanillaMask };
        try
        {
            Check("a flat floor leaves the cage volume clear", () =>
            {
                Floor();
                AssertVolume(true);
            });
            Check("a2 walls flush with all four footprint edges leave the cage clear", () =>
            {
                Floor();
                Box("east wall", new Vector3(2.25f, 2.5f, 0f), new Vector3(.5f, 5f, 5f));
                Box("west wall", new Vector3(-2.25f, 2.5f, 0f), new Vector3(.5f, 5f, 5f));
                Box("north wall", new Vector3(0f, 2.5f, 2.25f), new Vector3(4f, 5f, .5f));
                Box("south wall", new Vector3(0f, 2.5f, -2.25f), new Vector3(4f, 5f, .5f));
                AssertVolume(true);
            });
            Check("a3 a single floor mesh with a 0.05 m patch leaves the cage clear", RaisedFloorPatch);
            Check("b a non-convex staircase through the cage is rejected", () =>
            {
                Floor();
                AssertVolume(false, Staircase());
            });
            Check("b2 floor and staircase in one non-convex collider are rejected", () =>
            {
                AssertVolume(false, Staircase(includeFloor: true));
            });
            Check("b3 a staircase through the cage at yaw 90 is rejected", () =>
            {
                Floor();
                var stairs = Staircase();
                stairs.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                AssertVolume(false, stairs, 90f);
            });
            Check("c the same staircase 0.3 m outside the footprint is clear", () =>
            {
                Floor();
                var stairs = Staircase();
                stairs.transform.position = Vector3.right * (2.3f - stairs.sharedMesh.bounds.min.x);
                AssertVolume(true);
            });
            Check("d a layer-28 rail crossing the cage is rejected", () =>
            {
                Floor();
                var rail = Box("railing", new Vector3(0f, 1f, 0f), new Vector3(6f, .2f, .2f), 28);
                AssertVolume(false, rail);
            });
            Check("d2 the identical rail on layer 3 is filtered out", () =>
            {
                Floor();
                Box("filtered rail", new Vector3(0f, 1f, 0f), new Vector3(6f, .2f, .2f), 3);
                AssertVolume(true);
            });
            Check("e an obstacle at 2.4-2.8 m is rejected", () =>
            {
                Floor();
                var obstacle = Box("high obstacle", new Vector3(0f, 2.6f, 0f), new Vector3(1f, .4f, 1f));
                AssertVolume(false, obstacle);
            });
            Check("e2 a ceiling beginning at 4.32 m leaves the cage clear", () =>
            {
                Floor();
                Box("ceiling", new Vector3(0f, 4.57f, 0f), new Vector3(10f, .5f, 10f));
                AssertVolume(true);
            });
            Check("e3 a trigger filling the cage is ignored", () =>
            {
                Floor();
                var trigger = Box("trigger", new Vector3(0f, 2.1f, 0f), new Vector3(4f, 4.2f, 4f));
                trigger.isTrigger = true;
                AssertVolume(true);
            });
            Check("f a blocked entrance-facing stand selects a clear deterministic side", () =>
            {
                Floor(30f);
                LeverWall(0f);
                Assert(!PestControlCageSite.TryResolveLeverPose(Center, 0f, FootprintMeters, null,
                    out var refusedLever, out var refusedRotation, out var refusedStand), "the +Z wall did not block every lever slot");
                Assert(refusedLever.Equals(default(Vector3)) && refusedRotation.Equals(default(Quaternion))
                    && refusedStand.Equals(default(Vector3)),
                    "a refused lever solve still handed out a pose: lever=" + refusedLever + " stand=" + refusedStand);
                BakeNavigation();
                AssertLeverSelection(entranceFacing: false);
            });
            Check("f0 an open stand keeps the entrance-facing side", () =>
            {
                Floor(30f);
                BakeNavigation();
                AssertLeverSelection(entranceFacing: true);
            });
            Check("f2 walls blocking all four sides reject the lever with a reason", AllLeverSidesBlocked);
            Check("g a clear stand on a NavMesh island selects another side", IsolatedLeverStand);
            Check("h layer-28 rails block the entrance-facing stand", RailingLeverStand);
            Check("i a wall between the cage and the entrance-facing stand rejects that side", WallBetweenLeverStand);
            Check("j a stand outside the cage room rejects that side", StandOutsideRoom);
            Check("k an open room keeps the entrance-facing stand inside the room", OpenRoomKeepsStand);
        }
        finally
        {
            ClearRow();
            StartOfRound.Instance = null;
        }

        string report = string.Join("\n", Results) + $"\nFailures: {Failed}\nPEST CONTROL VOLUME CHECKS COMPLETE\n";
        File.WriteAllText(Path.Combine(Application.dataPath, "../results.txt"), report);
        Debug.Log(report);
        EditorApplication.Exit(Failed == 0 ? 0 : 1);
    }

    /// <summary>Records a row without allowing its geometry or navigation to leak into the next row.</summary>
    private static void Check(string name, Action test)
    {
        ClearRow();
        try
        {
            test();
            Results.Add("PASS " + name);
        }
        catch (Exception e)
        {
            Failed++;
            Results.Add("FAIL " + name + ": " + e.Message);
        }
        finally
        {
            ClearRow();
        }
    }

    /// <summary>Removes registered navigation before destroying its data and the row's colliders.</summary>
    private static void ClearRow()
    {
        NavMesh.RemoveAllNavMeshData();
        for (int i = Objects.Count - 1; i >= 0; i--)
            if (Objects[i] != null) UnityEngine.Object.DestroyImmediate(Objects[i]);
        Objects.Clear();
        Physics.SyncTransforms();
    }

    private static void Assert(bool value, string why)
    {
        if (!value) throw new Exception(why);
    }

    /// <summary>Checks the decision and the exact collider rather than accepting any rejection.</summary>
    private static void AssertVolume(bool expectedClear, Collider expectedBlocker = null, float yaw = 0f)
    {
        Physics.SyncTransforms();
        bool clear = PestControlCageSite.IsCageVolumeClear(Center, yaw, FootprintMeters, TopMeters, out var blocker);
        string actual = blocker != null ? blocker.name : "none";
        string expected = expectedBlocker != null ? expectedBlocker.name : "none";
        Assert(clear == expectedClear, "expected volume clear=" + expectedClear + ", got " + clear + "; blocker=" + actual);
        Assert(blocker == expectedBlocker, "expected blocker=" + expected + ", got " + actual);
    }

    /// <summary>Creates a physical box and publishes its transform before any query.</summary>
    private static BoxCollider Box(string name, Vector3 position, Vector3 size, int layer = 0, float yaw = 0f)
    {
        var obj = new GameObject(name);
        Objects.Add(obj);
        obj.layer = layer;
        obj.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        var collider = obj.AddComponent<BoxCollider>();
        collider.size = size;
        Physics.SyncTransforms();
        return collider;
    }

    /// <summary>Places the slab's top face at the cage's floor plane.</summary>
    private static void Floor(float size = 20f)
    {
        Box("floor", new Vector3(0f, -.5f, 0f), new Vector3(size, 1f, size));
    }

    private static void RaisedFloorPatch()
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        AddBox(vertices, triangles, new Vector3(-10f, -.5f, -10f), new Vector3(10f, 0f, 10f));
        AddBox(vertices, triangles, new Vector3(-.5f, 0f, -.5f), new Vector3(.5f, .05f, .5f));
        MeshCollider("floor with raised patch", vertices, triangles);
        AssertVolume(true);
    }

    /// <summary>Builds 18 real risers and treads, diagonally from a cage corner to a height of 3.24 m.</summary>
    private static MeshCollider Staircase(bool includeFloor = false)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        const int steps = 18;
        const float rise = .18f;
        const float run = .28f;
        const float halfWidth = .3f;
        for (int i = 0; i < steps; i++)
        {
            float z0 = i * run;
            float z1 = (i + 1) * run;
            float below = i * rise;
            float top = (i + 1) * rise;
            AddQuad(vertices, triangles, new Vector3(-halfWidth, top, z0), new Vector3(-halfWidth, top, z1),
                new Vector3(halfWidth, top, z1), new Vector3(halfWidth, top, z0));
            AddQuad(vertices, triangles, new Vector3(-halfWidth, below, z0), new Vector3(-halfWidth, top, z0),
                new Vector3(halfWidth, top, z0), new Vector3(halfWidth, below, z0));
            AddQuad(vertices, triangles, new Vector3(-halfWidth, 0f, z0), new Vector3(-halfWidth, 0f, z1),
                new Vector3(-halfWidth, top, z1), new Vector3(-halfWidth, top, z0));
            AddQuad(vertices, triangles, new Vector3(halfWidth, 0f, z0), new Vector3(halfWidth, top, z0),
                new Vector3(halfWidth, top, z1), new Vector3(halfWidth, 0f, z1));
        }
        float length = steps * run;
        AddQuad(vertices, triangles, new Vector3(-halfWidth, 0f, length), new Vector3(halfWidth, 0f, length),
            new Vector3(halfWidth, steps * rise, length), new Vector3(-halfWidth, steps * rise, length));
        AddQuad(vertices, triangles, new Vector3(-halfWidth, 0f, 0f), new Vector3(halfWidth, 0f, 0f),
            new Vector3(halfWidth, 0f, length), new Vector3(-halfWidth, 0f, length));
        Quaternion rotation = Quaternion.Euler(0f, 45f, 0f);
        Vector3 corner = new Vector3(-1.8f, 0f, -1.8f);
        for (int i = 0; i < vertices.Count; i++) vertices[i] = corner + rotation * vertices[i];
        if (includeFloor)
            AddBox(vertices, triangles, new Vector3(-10f, -.5f, -10f), new Vector3(10f, 0f, 10f));
        return MeshCollider(includeFloor ? "floor and stairs" : "stairs", vertices, triangles);
    }

    /// <summary>Keeps all supplied triangles in one non-convex collider, including a combined floor when requested.</summary>
    private static MeshCollider MeshCollider(string name, List<Vector3> vertices, List<int> triangles)
    {
        var mesh = new Mesh { name = name };
        Objects.Add(mesh);
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        var obj = new GameObject(name);
        Objects.Add(obj);
        var collider = obj.AddComponent<MeshCollider>();
        collider.convex = false;
        collider.sharedMesh = mesh;
        Physics.SyncTransforms();
        return collider;
    }

    /// <summary>Adds an outward-wound quad to the fixture's collision mesh.</summary>
    private static void AddQuad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int first = vertices.Count;
        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);
        vertices.Add(d);
        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }

    /// <summary>Adds all six faces of a slab without creating a separate collider.</summary>
    private static void AddBox(List<Vector3> vertices, List<int> triangles, Vector3 min, Vector3 max)
    {
        AddQuad(vertices, triangles, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z));
        AddQuad(vertices, triangles, new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, min.y, max.z), new Vector3(min.x, min.y, max.z));
        AddQuad(vertices, triangles, new Vector3(min.x, min.y, min.z), new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z));
        AddQuad(vertices, triangles, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z),
            new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z));
        AddQuad(vertices, triangles, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z),
            new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z));
        AddQuad(vertices, triangles, new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z));
    }

    /// <summary>Blocks every outset and tangent slide on one side, while leaving the other sides usable.</summary>
    private static void LeverWall(float yaw)
    {
        // World +Z spans 2.5..8 m (0.5..6 m beyond the edge), so even the minimum-outset stand is blocked.
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        Box("lever wall " + yaw, rotation * new Vector3(0f, 1.5f, 5.25f), new Vector3(6f, 3f, 5.5f), yaw: yaw);
    }

    /// <summary>Bakes the physical row, failing explicitly if this editor cannot provide runtime navigation.</summary>
    private static void BakeNavigation()
    {
        Physics.SyncTransforms();
        try
        {
            var bounds = new Bounds(new Vector3(0f, 2f, 0f), new Vector3(32f, 12f, 32f));
            var sources = new List<NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
                new List<NavMeshBuildMarkup>(), sources);
            var data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources, bounds,
                Vector3.zero, Quaternion.identity);
            Assert(data != null, "BuildNavMeshData returned no data");
            Objects.Add(data);
            var instance = NavMesh.AddNavMeshData(data);
            Assert(instance.valid, "AddNavMeshData returned an invalid instance");
            Assert(NavMesh.SamplePosition(Entrance, out _, .5f, NavMesh.AllAreas), "the entrance floor did not bake");
        }
        catch (Exception e)
        {
            throw new Exception("navmesh bake unavailable: " + e.Message, e);
        }
    }

    /// <summary>Checks the independent operator envelope, including the Railing layer and excluding triggers.</summary>
    private static void AssertStandClear(Vector3 stand)
    {
        bool blocked = Physics.CheckCapsule(stand + Vector3.up * (.15f + .5f), stand + Vector3.up * (1.8f - .5f),
            .5f, StandMask, QueryTriggerInteraction.Ignore);
        Assert(!blocked, "the selected 0.5 m operator capsule overlaps facility geometry at " + stand);
    }

    /// <summary>
    /// Checks host side choice, then that the host's accessory finalization, which re-resolves the
    /// lever at the selected yaw, lands on the same pose: that pose is the one the trap replicates
    /// and every peer builds, so the selection and the replicated pose must not drift apart.
    /// </summary>
    private static void AssertLeverSelection(bool entranceFacing, bool requireNavReason = false)
    {
        bool selected = PestControlCageSite.TrySelectLeverYaw(Center, 0f, FootprintMeters, Entrance,
            out float leverYaw, out var leverPosition, out var leverRotation, out var stand, out int sideRank, out string failure);
        Assert(selected, "no reachable lever side was selected: " + failure);
        if (entranceFacing)
        {
            Assert(sideRank == 0 && Mathf.Abs(Mathf.DeltaAngle(leverYaw, 0f)) < .001f,
                "the open +Z side was not selected: rank=" + sideRank + " yaw=" + leverYaw);
        }
        else
        {
            Assert(sideRank > 0 && sideRank < 4 && Mathf.Abs(Mathf.DeltaAngle(leverYaw, 0f)) > .001f,
                "the rejected +Z side was selected: rank=" + sideRank + " yaw=" + leverYaw);
        }
        AssertStandClear(stand);
        Assert(PestControlCageSite.TryResolveLeverPose(Center, leverYaw, FootprintMeters, null,
            out var finalPosition, out var finalRotation, out var finalStand), "the host could not re-resolve the selected lever side");
        Assert(Vector3.Distance(finalPosition, leverPosition) <= .001f,
            "the selected and replicated host lever positions differ: selected=" + leverPosition + " replicated=" + finalPosition);
        Assert(Vector3.Distance(finalStand, stand) <= .001f && Quaternion.Angle(finalRotation, leverRotation) <= .001f,
            "the selected and replicated host lever orientation or stand point differ");
        if (requireNavReason)
        {
            int start = failure != null ? failure.IndexOf("s0:", StringComparison.Ordinal) : -1;
            Assert(start >= 0, "no failure reason for entrance-facing side 0: " + failure);
            int end = failure.IndexOf(" s", start + 3, StringComparison.Ordinal);
            string reason = end >= 0 ? failure.Substring(start, end - start) : failure.Substring(start);
            Assert(reason.IndexOf("nav", StringComparison.OrdinalIgnoreCase) >= 0,
                "side 0 did not report its navigation rejection: " + failure);
        }
    }

    private static void AllLeverSidesBlocked()
    {
        Floor(30f);
        LeverWall(0f);
        LeverWall(90f);
        LeverWall(180f);
        LeverWall(270f);
        BakeNavigation();
        bool selected = PestControlCageSite.TrySelectLeverYaw(Center, 0f, FootprintMeters, Entrance,
            out _, out var lever, out var rotation, out var stand, out int sideRank, out string failure);
        Assert(!selected, "a lever was selected despite walls blocking all four sides");
        Assert(!string.IsNullOrWhiteSpace(failure), "the all-sides rejection did not explain its failure");
        Assert(lever.Equals(default(Vector3)) && rotation.Equals(default(Quaternion)) && stand.Equals(default(Vector3))
            && sideRank == -1,
            "the all-sides rejection still handed out a lever pose: lever=" + lever + " stand=" + stand + " rank=" + sideRank);
    }

    /// <summary>Leaves every +Z slot physically clear inside a closed, full-height navigation island.</summary>
    private static void IsolatedLeverStand()
    {
        Floor(30f);
        // Inner faces: x = +/-3.25, z = 2.45 and 7.2. The 0.4 m walls overlap at every corner.
        Box("island west", new Vector3(-3.45f, 2f, 4.825f), new Vector3(.4f, 4f, 5.55f));
        Box("island east", new Vector3(3.45f, 2f, 4.825f), new Vector3(.4f, 4f, 5.55f));
        // The cage-side wall carries a 0.2 m slit on the lever axis: a line of sight through it
        // reaches the stand (no wall between), while a 0.5 m agent cannot pass, so the island stays closed.
        Box("island south west", new Vector3(-1.875f, 2f, 2.25f), new Vector3(3.55f, 4f, .4f));
        Box("island south east", new Vector3(1.875f, 2f, 2.25f), new Vector3(3.55f, 4f, .4f));
        Box("island north", new Vector3(0f, 2f, 7.4f), new Vector3(7.3f, 4f, .4f));
        Assert(PestControlCageSite.TryResolveLeverPose(Center, 0f, FootprintMeters, null,
            out _, out _, out var islandStand), "the island's +Z stand is not physically clear");
        AssertStandClear(islandStand);
        BakeNavigation();
        Assert(NavMesh.SamplePosition(Entrance, out var entranceHit, .5f, NavMesh.AllAreas), "the entrance has no navigation");
        Assert(NavMesh.SamplePosition(islandStand, out var standHit, .5f, NavMesh.AllAreas), "the enclosed stand did not bake as an island");
        var path = new NavMeshPath();
        bool found = NavMesh.CalculatePath(entranceHit.position, standHit.position, NavMesh.AllAreas, path);
        Assert(!found || path.status != NavMeshPathStatus.PathComplete, "the closed wall ring unexpectedly has a complete path");
        AssertLeverSelection(entranceFacing: false, requireNavReason: true);
    }

    /// <summary>Separately proves the physical stand check rejects layer 28, not merely the navigation bake.</summary>
    private static void RailingLeverStand()
    {
        Floor(30f);
        // Covers every stand slot, while the minimum-outset lever body remains clear of its near face.
        Box("stand railing", new Vector3(0f, 1f, 4.65f), new Vector3(6f, .2f, 2.9f), 28);
        Assert(!PestControlCageSite.TryResolveLeverPose(Center, 0f, FootprintMeters, null,
            out _, out _, out _), "a layer-28 rail through every +Z operator slot was ignored");
        BakeNavigation();
        AssertLeverSelection(entranceFacing: false);
    }

    /// <summary>A thin wall between the cage edge and every +Z slot leaves each slot physically clear, so only the line of sight rejects it.</summary>
    private static void WallBetweenLeverStand()
    {
        Floor(30f);
        // z = 2.3..2.5: past the cage edge (2.0), short of the nearest lever body (2.85 - 0.25 = 2.6).
        Box("thin wall", new Vector3(0f, 1.5f, FootprintMeters * .5f + .4f), new Vector3(8f, 3f, .2f));
        BakeNavigation();
        bool selected = PestControlCageSite.TrySelectLeverYaw(Center, 0f, FootprintMeters, Entrance,
            out float leverYaw, out _, out _, out var stand, out int sideRank, out string failure);
        Assert(selected, "no reachable lever side was selected around the wall: " + failure);
        Assert(sideRank > 0 && Mathf.Abs(Mathf.DeltaAngle(leverYaw, 0f)) > .001f,
            "the +Z side behind the wall was selected: rank=" + sideRank + " yaw=" + leverYaw);
        AssertStandClear(stand);
        Vector3 chest = Center + Vector3.up * 1.5f;
        Assert(!Physics.Linecast(chest, stand + Vector3.up * 1.5f, StandMask, QueryTriggerInteraction.Ignore),
            "a wall stands between the cage centre and the selected stand " + stand);
    }

    /// <summary>The room's +Z face sits between the cage edge and the +Z stand, so that side leaves the room.</summary>
    private static void StandOutsideRoom()
    {
        Floor(30f);
        BakeNavigation();
        var room = new Bounds(Vector3.zero, Vector3.zero);
        room.SetMinMax(new Vector3(-8f, -1f, -8f), new Vector3(8f, 6f, FootprintMeters * .5f + 1f));
        bool selected = PestControlCageSite.TrySelectLeverYaw(Center, 0f, FootprintMeters, Entrance,
            out float leverYaw, out var lever, out _, out var stand, out int sideRank, out string failure, room);
        Assert(selected, "no lever side was selected inside the room: " + failure);
        Assert(sideRank > 0 && Mathf.Abs(Mathf.DeltaAngle(leverYaw, 0f)) > .001f,
            "the +Z side outside the room was selected: rank=" + sideRank + " yaw=" + leverYaw);
        Assert(failure.IndexOf("s0:outside-room", StringComparison.Ordinal) >= 0,
            "side 0 did not report outside-room: " + failure);
        Assert(InsideXZ(room, lever) && InsideXZ(room, stand),
            "the selected lever " + lever + " or stand " + stand + " is outside the room");
    }

    private static void OpenRoomKeepsStand()
    {
        Floor(30f);
        BakeNavigation();
        var room = new Bounds(Vector3.zero, Vector3.zero);
        room.SetMinMax(new Vector3(-12f, -1f, -12f), new Vector3(12f, 6f, 12f));
        bool selected = PestControlCageSite.TrySelectLeverYaw(Center, 0f, FootprintMeters, Entrance,
            out float leverYaw, out var lever, out _, out var stand, out int sideRank, out string failure, room);
        Assert(selected, "no lever side was selected in the open room: " + failure);
        Assert(sideRank == 0 && Mathf.Abs(Mathf.DeltaAngle(leverYaw, 0f)) < .001f,
            "the entrance-facing side was not kept: rank=" + sideRank + " yaw=" + leverYaw);
        Assert(InsideXZ(room, lever) && InsideXZ(room, stand),
            "the selected lever " + lever + " or stand " + stand + " is outside the room");
    }

    private static bool InsideXZ(Bounds room, Vector3 point)
    {
        return point.x >= room.min.x && point.x <= room.max.x && point.z >= room.min.z && point.z <= room.max.z;
    }
}
