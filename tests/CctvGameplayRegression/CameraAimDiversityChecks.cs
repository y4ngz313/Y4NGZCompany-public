using System;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Cameras.Placement;
using static Checks;

// #1741: cross-instance dedup and the aim-diversity term. These rows run the production
// rules (CameraAimDiversityLogic, linked from src, see the csproj).
internal static class CameraAimDiversityChecks
{
    private static readonly AimVector Origin = new AimVector(0f, 0f, 0f);

    internal static void Run()
    {
        RunCrossInstanceDedupRows();
        RunDiversityRows();
        RunMountClassRows();
        Console.WriteLine("CCTV camera aim diversity checks passed.");
    }

    private static void RunCrossInstanceDedupRows()
    {
        // A1: the first instance of a tile prefab is placed with a wall camera aiming along local +x.
        var placed = new List<PlacedAimPose>
        {
            Pose(new AimVector(0f, 0f, 0f), Dir(0f), Dir(0f), PlacementMountClass.Wall, "storageroom"),
        };

        // The second instance's candidates, best first: the same local aim, 20 degrees off, then 40 degrees off.
        AimVector[] localAims = { Dir(0f), Dir(20f), Dir(40f) };
        var scores = new List<float> { 900f, 850f, 800f };
        var conflicts = new List<bool>();
        foreach (AimVector local in localAims)
            conflicts.Add(CameraAimDiversityLogic.ConflictsWithSameNameInstance(local, PlacementMountClass.Wall, "storageroom", placed));
        Check(conflicts[0] && conflicts[1] && !conflicts[2],
            "Same-name wall candidates 0 and 20 degrees off must conflict and 40 degrees off must not");
        int chosen = CameraAimDiversityLogic.ChooseIndex(scores, conflicts, out int best);
        Check(best == 0, "The best index must be the highest score, got " + best);
        Check(chosen == 2, "Dedup must pick the next candidate whose local aim differs by 35 degrees or more, got " + chosen);
        Check(CameraAimDiversityLogic.AngleDeg(localAims[chosen], placed[0].LocalForward) >= CameraAimDiversityLogic.CrossInstanceMinAimDeltaDeg,
            "The chosen candidate must differ from the placed instance by at least 35 degrees");

        // The same local aim on a different mount class is a different view.
        Check(!CameraAimDiversityLogic.ConflictsWithSameNameInstance(Dir(0f), PlacementMountClass.Ceiling, "storageroom", placed),
            "A same-aim candidate on a different mount class must not conflict");

        // Names compare ignoring case.
        Check(CameraAimDiversityLogic.ConflictsWithSameNameInstance(Dir(0f), PlacementMountClass.Wall, "StorageRoom", placed),
            "Normalized names must compare ignoring case");

        // A different prefab never conflicts, whatever its aim and mount.
        Check(!CameraAimDiversityLogic.ConflictsWithSameNameInstance(Dir(0f), PlacementMountClass.Wall, "boilerroom", placed),
            "Different tile names must never conflict");

        // Every candidate conflicts: the best one still covers the tile.
        var allConflict = new List<bool> { true, true, true };
        Check(CameraAimDiversityLogic.ChooseIndex(scores, allConflict, out _) == 0,
            "When every candidate conflicts the best index must be kept");

        // The diagnostic out-values: one same-name pose placed, smallest same-mount delta.
        CameraAimDiversityLogic.ConflictsWithSameNameInstance(
            Dir(40f), PlacementMountClass.Wall, "storageroom", placed, out int sameNamePlaced, out float minDeltaDeg);
        Check(sameNamePlaced == 1 && Math.Abs(minDeltaDeg - 40f) < 0.01f,
            $"Expected sameNamePlaced=1 minDeltaDeg=40, got {sameNamePlaced} {minDeltaDeg:F2}");
    }

    private static void RunDiversityRows()
    {
        AimVector fwd = Dir(0f);

        // A same-mount neighbour 10 m away aiming 10 degrees apart costs one neighbour penalty.
        var neighbour = new List<PlacedAimPose>
        {
            Pose(new AimVector(10f, 0f, 0f), Dir(10f), Dir(10f), PlacementMountClass.Wall, "a"),
        };
        float near = CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, false, Origin, neighbour, 1f);
        Check(near < 0f && Math.Abs(near + CameraAimDiversityLogic.DiversityPenaltyPerNeighbour) < 0.01f,
            "A same-mount neighbour 10 m away aiming 10 degrees apart must cost one penalty, got " + near);

        // Weight scales the term; weight 0 disables it.
        Check(Math.Abs(CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, false, Origin, neighbour, 2f)
                       + 2f * CameraAimDiversityLogic.DiversityPenaltyPerNeighbour) < 0.01f,
            "Weight 2 must double the penalty");
        Check(CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, true, new AimVector(6f, 0f, 0f), neighbour, 0f) == 0f,
            "Weight 0 must disable the diversity term");

        // Outside the 18 m radius or the 4 m floor band, or on another mount class: no penalty.
        var far = new List<PlacedAimPose> { Pose(new AimVector(20f, 0f, 0f), Dir(10f), Dir(10f), PlacementMountClass.Wall, "a") };
        Check(CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, false, Origin, far, 1f) == 0f,
            "A neighbour 20 m away must not be penalised");
        var above = new List<PlacedAimPose> { Pose(new AimVector(3f, 5f, 0f), Dir(10f), Dir(10f), PlacementMountClass.Wall, "a") };
        Check(CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, false, Origin, above, 1f) == 0f,
            "A neighbour 5 m above must not be penalised");
        Check(CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Ceiling, false, Origin, neighbour, 1f) == 0f,
            "A neighbour on another mount class must not be penalised");

        // At most two neighbours are penalised.
        var crowd = new List<PlacedAimPose>
        {
            Pose(new AimVector(5f, 0f, 0f), Dir(5f), Dir(5f), PlacementMountClass.Wall, "a"),
            Pose(new AimVector(8f, 0f, 0f), Dir(-5f), Dir(-5f), PlacementMountClass.Wall, "b"),
            Pose(new AimVector(12f, 0f, 0f), Dir(0f), Dir(0f), PlacementMountClass.Wall, "c"),
        };
        float crowded = CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, false, Origin, crowd, 1f);
        Check(Math.Abs(crowded + CameraAimDiversityLogic.DiversityMaxPenalisedNeighbours * CameraAimDiversityLogic.DiversityPenaltyPerNeighbour) < 0.01f,
            "Three similar neighbours must cost only two penalties, got " + crowded);

        // An aimed doorway no placed feed covers earns the bonus.
        var none = new List<PlacedAimPose>();
        var doorway = new AimVector(6f, 0f, 0f);
        Check(Math.Abs(CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, true, doorway, none, 1f)
                       - CameraAimDiversityLogic.DoorwayCoverageBonus) < 0.01f,
            "An uncovered aimed doorway must earn the coverage bonus");

        // A placed feed 40 degrees off the doorway (inside the ~45.6 degree half FOV) covers it; 50 degrees does not.
        Check(CameraAimDiversityLogic.FeedHalfHorizontalFovDeg > 45f && CameraAimDiversityLogic.FeedHalfHorizontalFovDeg < 46f,
            "Feed half horizontal FOV must be atan(tan(37.5)*4/3), got " + CameraAimDiversityLogic.FeedHalfHorizontalFovDeg);
        var watcherPos = new AimVector(0f, 0f, -6f);
        AimVector toDoorway = Dir(45f); // watcherPos -> doorway (6, 0, 0) runs at 45 degrees in XZ
        var covering = new List<PlacedAimPose>
        {
            Pose(watcherPos, Rotate(toDoorway, 40f), Dir(0f), PlacementMountClass.Ceiling, "w"),
        };
        Check(CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, true, doorway, covering, 1f) == 0f,
            "A doorway inside a placed feed's half FOV must not earn the bonus");
        var missing = new List<PlacedAimPose>
        {
            Pose(watcherPos, Rotate(toDoorway, 50f), Dir(0f), PlacementMountClass.Ceiling, "w"),
        };
        Check(Math.Abs(CameraAimDiversityLogic.DiversityDelta(Origin, fwd, PlacementMountClass.Wall, true, doorway, missing, 1f)
                       - CameraAimDiversityLogic.DoorwayCoverageBonus) < 0.01f,
            "A doorway outside every placed feed's half FOV must earn the bonus");

        // A2 metric: pairs within the neighbourhood aiming within 25 degrees, mount ignored.
        var trio = new List<PlacedAimPose>
        {
            Pose(new AimVector(0f, 0f, 0f), Dir(0f), Dir(0f), PlacementMountClass.Wall, "a"),
            Pose(new AimVector(5f, 0f, 0f), Dir(20f), Dir(20f), PlacementMountClass.Ceiling, "b"),
            Pose(new AimVector(5f, 0f, 5f), Dir(90f), Dir(90f), PlacementMountClass.Wall, "c"),
        };
        Check(CameraAimDiversityLogic.CountSimilarPairs(trio) == 1,
            "Only the 20-degree pair counts as similar, got " + CameraAimDiversityLogic.CountSimilarPairs(trio));
        trio.Add(Pose(new AimVector(40f, 0f, 0f), Dir(0f), Dir(0f), PlacementMountClass.Wall, "d"));
        Check(CameraAimDiversityLogic.CountSimilarPairs(trio) == 1,
            "A same-aim pose 40 m from its twin must not add a similar pair");
    }

    private static void RunMountClassRows()
    {
        const string header = CameraAimDiversityLogic.DoorwayHeaderAimProfile;
        Check(CameraAimDiversityLogic.ClassifyReviewed(true, 105, null) == PlacementMountClass.Ceiling,
            "A ceiling-mounted reviewed pose is Ceiling");
        Check(CameraAimDiversityLogic.ClassifyReviewed(false, 153, null) == PlacementMountClass.Corner,
            "A reviewed wall pose with corner id 1xx is Corner");
        Check(CameraAimDiversityLogic.ClassifyReviewed(false, 253, null) == PlacementMountClass.Wall,
            "A reviewed wall pose with corner id 2xx is Wall");
        Check(CameraAimDiversityLogic.ClassifyReviewed(false, 899, "focus-target") == PlacementMountClass.Wall,
            "A reviewed pose with an out-of-range corner id is Wall");
        Check(CameraAimDiversityLogic.ClassifyReviewed(false, 295, header) == PlacementMountClass.DoorwayHeader,
            "A reviewed header pose (corner id 295) is DoorwayHeader");
        Check(CameraAimDiversityLogic.ClassifyReviewed(false, 295, "Hallway-Doorway-Header") == PlacementMountClass.Wall,
            "The header aim profile compares ordinally");

        // A reviewed header and the identical procedural header are the same view.
        var placedHeader = new List<PlacedAimPose>
        {
            Pose(new AimVector(0f, 0f, 0f), Dir(0f), Dir(0f),
                CameraAimDiversityLogic.ClassifyReviewed(false, 295, header), "storageroom"),
        };
        Check(CameraAimDiversityLogic.ConflictsWithSameNameInstance(Dir(0f), PlacementMountClass.DoorwayHeader, "storageroom", placedHeader),
            "A reviewed header and a procedural header with the same local aim must conflict");
    }

    private static PlacedAimPose Pose(AimVector pos, AimVector fwd, AimVector localFwd, PlacementMountClass mount, string name) =>
        new PlacedAimPose(pos, fwd, localFwd, mount, name);

    // Horizontal unit vector at the given angle from +x towards +z.
    private static AimVector Dir(float degrees)
    {
        double r = degrees * Math.PI / 180.0;
        return new AimVector((float)Math.Cos(r), 0f, (float)Math.Sin(r));
    }

    private static AimVector Rotate(AimVector v, float degrees)
    {
        double r = degrees * Math.PI / 180.0;
        double c = Math.Cos(r), s = Math.Sin(r);
        return new AimVector((float)(v.X * c - v.Z * s), v.Y, (float)(v.X * s + v.Z * c));
    }
}
