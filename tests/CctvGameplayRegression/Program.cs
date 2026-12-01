using System;
using System.IO;
using static Checks;

internal static class Program
{
    private static int Main(string[] args)
    {
        string root = RepoRoot.Find();
        if (args.Length != 0)
        {
            if (args[0] != "--power-contract-only" ||
                (args.Length != 1 && (args.Length != 3 || args[1] != "--source-root")))
                throw new ArgumentException("Usage: --power-contract-only [--source-root <candidate-or-base-tree>]");
            return PowerContractChecks.Run(args.Length == 3 ? Path.GetFullPath(args[2]) : root) == 0 ? 0 : 1;
        }
        if (PowerContractChecks.Run(root) != 0) return 1;
        PresentationChecks.Run();
        ExposureChecks.Run();
        FocusInputLockChecks.Run();
        ArmsOwnershipChecks.Run();
        ExitCameraPoseChecks.Run();
        FpvAndStabilizerChecks.Run();
        BezelButtonChecks.Run();
        ShipCameraFeedChecks.Run();
        RenderBudgetChecks.Run();
        UnmannedPerfChecks.Run();
        VanillaMonitorGateChecks.Run();
        TileAabbMemoChecks.Run();
        HudDimPrewarmChecks.Run();
        DiagnosticLogPolicyChecks.Run();
        StickyNoteRestoreChecks.Run();
        HudSkinChecks.Run();
        SecurityPassiveChecks.Run();
        SecurityPresentationChecks.Run();
        DetectionEligibilityChecks.Run();
        LockdownEntranceLeafChecks.Run();
        LockdownHolderChecks.Run();
        OperatorEntryChecks.Run();
        MainframeTerminalChecks.Run(root);
        MainframeAudioChecks.Run();
        SecurityDroneChecks.Run();
        SecurityDroneZapChecks.Run();
        DynamicFeedOrderChecks.Run();
        OperatorRadarNavigationChecks.Run();
        StationZoomInputChecks.Run();
        SecurityDroneBundleChecks.Run();
        CctvIntercomPaChecks.Run();
        RadarMarkerChecks.Run();
        RunMountDepthLogicChecks();
        RunAlarmSocketTopChecks();
        StructuralMountChecks.Run();
        FixtureRendererOverlapChecks.Run();
        CameraAimDiversityChecks.Run();

        Console.WriteLine("LethalCCTV gameplay regression tests passed.");
        return 0;
    }

    // Deterministic checks against the production depth-vote logic
    // (compiled into this harness from src, see the csproj) that decides
    // clutter re-targeting (#645). Scenarios encode the issue's failure
    // geometry: a pipe 0.25m proud of the wall.
    private static void RunMountDepthLogicChecks()
    {
        const float voteTol = 0.1f;     // ClutterDepthVoteToleranceM

        // Narrow pipe in front of the wall: all four lateral rays pass the
        // pipe and answer at the wall's depth — majority votes "second",
        // authorizing re-target onto the structural wall.
        float[] e1 = { 2.00f, 2.00f, 2.00f, 2.00f }; // pipe plane
        float[] e2 = { 2.25f, 2.25f, 2.25f, 2.25f }; // wall plane
        float[] narrow = { 2.25f, 2.26f, 2.24f, 2.25f };
        Assert(Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(narrow, e1, e2, voteTol),
            "Narrow protrusion must be detected when lateral rays reach the wall.");

        // Wide structural face (column/alcove): lateral rays answer at the
        // first surface's own depth — no majority, no re-target.
        float[] wide = { 2.00f, 2.01f, 1.99f, 2.00f };
        Assert(!Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(wide, e1, e2, voteTol),
            "Wide structural surface must never be re-targeted.");

        // Split vote (2 of 4 at the wall) is NOT a majority: the first
        // surface is a partial ledge, keep the original hit.
        float[] split = { 2.00f, 2.25f, 2.00f, 2.25f };
        Assert(!Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(split, e1, e2, voteTol),
            "A split lateral vote must keep the original hit.");

        // Lateral misses vote for nothing; 3 of 4 at the wall is a majority.
        float[] mostlyWall = { 2.25f, 2.25f, -1f, 2.25f };
        Assert(Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(mostlyWall, e1, e2, voteTol),
            "Three of four wall votes must classify the first hit as clutter.");

        // Depths matching neither plane (angled clutter between the two)
        // vote for nothing.
        float[] neither = { 2.12f, 2.12f, 2.12f, 2.12f };
        Assert(!Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(neither, e1, e2, voteTol),
            "Depths matching neither plane must not authorize a re-target.");

        // Mismatched array lengths are a programming error and must fail
        // closed (no re-target).
        Assert(!Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(narrow, new float[3], e2, voteTol),
            "Mismatched expectation arrays must fail closed.");
    }

    private static void RunAlarmSocketTopChecks()
    {
        // Vary both elevation and socket height so a fixed lintel offset
        // cannot stand in for the production socket-height rule.
        float[] socketY = { -3.5f, 0f, 8.25f };
        float[] socketHeight = { 1.8f, 3.2f, 0.75f };
        float[] expectedTop = { -1.7f, 3.2f, 9f };
        for (int i = 0; i < socketY.Length; i++)
            Assert(Math.Abs(Y4NGZCompany.Facility.Security.AlarmPose.TopFromSocket(socketY[i], socketHeight[i]) - expectedTop[i]) <= 0.0001f,
                $"AlarmSocketTopUsesSocketHeight failed: socketY={socketY[i]} socketHeight={socketHeight[i]} expectedTop={expectedTop[i]} (socket-height regression).");
    }
}
