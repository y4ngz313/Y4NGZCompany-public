using System;
using System.Numerics;
using Y4NGZCompany.Facility.Cameras.Placement;
using static Checks;

internal static class FixtureRendererOverlapChecks
{
    internal static void Run()
    {
        var pipe = AxisAligned(new Vector3(0f, 3f, 0f), new Vector3(3f, 0.25f, 0.4f));
        var embeddedBody = AxisAligned(new Vector3(0f, 3f, 0f), new Vector3(0.22f, 0.18f, 0.30f));
        Check(FixtureRendererOverlapLogic.Overlaps(in embeddedBody, in pipe),
            "A3 body inside ceiling pipe must overlap");

        var clearBody = AxisAligned(new Vector3(0f, 2.47f, 0f), embeddedBody.HalfExtents);
        Check(!FixtureRendererOverlapLogic.Overlaps(in clearBody, in pipe),
            "A3 body 0.1 m below ceiling pipe must be clear");

        float diagonal = (float)Math.Sqrt(0.5);
        var rotatedPipe = new FixtureRendererOverlapLogic.Box(Vector3.Zero, new Vector3(2f, 0.1f, 0.1f),
            new Vector3(diagonal, diagonal, 0f), new Vector3(-diagonal, diagonal, 0f), Vector3.UnitZ);
        var cornerBody = AxisAligned(new Vector3(1f, -1f, 0f), embeddedBody.HalfExtents);
        var pipeAabb = AxisAligned(Vector3.Zero, new Vector3(2.1f * diagonal, 2.1f * diagonal, 0.1f));
        Check(FixtureRendererOverlapLogic.Overlaps(in cornerBody, in pipeAabb) &&
              !FixtureRendererOverlapLogic.Overlaps(in cornerBody, in rotatedPipe),
            "A3 rotated pipe must not reject a body only inside its axis-aligned bounds");

        var centralBody = AxisAligned(Vector3.Zero, embeddedBody.HalfExtents);
        var tiltedPipe = new FixtureRendererOverlapLogic.Box(
            new Vector3(0.60871446f, 0.28544247f, -0.37617135f), new Vector3(1.2f, 0.12f, 0.08f),
            new Vector3(-0.7872005f, 0.13574155f, 0.60157275f),
            new Vector3(0.05941385f, -0.9542441f, 0.2930671f),
            new Vector3(0.61382854f, 0.26644433f, 0.7431164f));
        Check(!FixtureRendererOverlapLogic.Overlaps(in centralBody, in tiltedPipe) &&
              !FixtureRendererOverlapLogic.Overlaps(in tiltedPipe, in centralBody),
            "A3 edge-cross-axis separation must keep a body clear of a tilted pipe");

        Check(FixtureRendererOverlapLogic.MatchesFixtureToken(new[] { "Mesh", "PipesCluster" }, out string pipeToken) &&
              pipeToken == "pipe", "A3 fixture ancestor must match pipe");
        Check(FixtureRendererOverlapLogic.MatchesFixtureToken(new[] { "CeilingCable_01" }, out string cableToken) &&
              cableToken == "cable", "A3 renderer name must match cable case-insensitively");
        Check(!FixtureRendererOverlapLogic.MatchesFixtureToken(new[] { "WallPanel" }, out string wallToken) &&
              wallToken == null, "A3 structural wall must not match fixture tokens");
        Check(FixtureRendererOverlapLogic.IsRoomShell(new Vector3(3f, 2.5f, 4f)),
            "A3 large three-axis bounds must be a room shell");
        Check(!FixtureRendererOverlapLogic.IsRoomShell(new Vector3(6f, 0.3f, 0.3f)),
            "A3 long thin pipe must not be a room shell");
        Check(FixtureRendererOverlapLogic.IsRoomShell(new Vector3(2f, 2f, 2f)) &&
              !FixtureRendererOverlapLogic.IsRoomShell(new Vector3(2f, 1.99f, 2f)),
            "A3 room-shell threshold must include exactly two metres on every extent");

        Console.WriteLine("Fixture renderer overlap checks passed (A3).");
    }

    private static FixtureRendererOverlapLogic.Box AxisAligned(Vector3 center, Vector3 extents)
        => new FixtureRendererOverlapLogic.Box(center, extents, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
}
