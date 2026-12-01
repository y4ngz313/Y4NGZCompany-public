using System;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

// #1741: the operator's arrows and PageUp/PageDown. These rows run the production routing table, cone
// pick and list step (OperatorRadarNavigation, linked from src, see the csproj).
internal static class OperatorRadarNavigationChecks
{
    private static readonly float Sqrt3 = (float)Math.Sqrt(3.0);

    internal static void Run()
    {
        RunRoutingRows();
        RunConePickRows();
        RunDisplaySpaceRows();
        RunFollowSourceRows();
        RunListStepRows();
        Console.WriteLine("CCTV operator radar navigation checks passed.");
    }

    private static void RunRoutingRows()
    {
        // Radar focused: arrows pick by direction (y up), PageUp/PageDown move the floor tab.
        CheckRoute(OperatorNavKey.Left, true, OperatorNavAction.DirectionalPick, -1, -1f, 0f);
        CheckRoute(OperatorNavKey.Right, true, OperatorNavAction.DirectionalPick, +1, 1f, 0f);
        CheckRoute(OperatorNavKey.Up, true, OperatorNavAction.DirectionalPick, -1, 0f, 1f);
        CheckRoute(OperatorNavKey.Down, true, OperatorNavAction.DirectionalPick, +1, 0f, -1f);
        CheckRoute(OperatorNavKey.PageUp, true, OperatorNavAction.FloorStep, +1, 0f, 0f);
        CheckRoute(OperatorNavKey.PageDown, true, OperatorNavAction.FloorStep, -1, 0f, 0f);

        // Radar not focused: every key steps the list; Left/Up/PageUp go back, Right/Down/PageDown forward.
        CheckRoute(OperatorNavKey.Left, false, OperatorNavAction.ListStep, -1, 0f, 0f);
        CheckRoute(OperatorNavKey.Right, false, OperatorNavAction.ListStep, +1, 0f, 0f);
        CheckRoute(OperatorNavKey.Up, false, OperatorNavAction.ListStep, -1, 0f, 0f);
        CheckRoute(OperatorNavKey.Down, false, OperatorNavAction.ListStep, +1, 0f, 0f);
        CheckRoute(OperatorNavKey.PageUp, false, OperatorNavAction.ListStep, -1, 0f, 0f);
        CheckRoute(OperatorNavKey.PageDown, false, OperatorNavAction.ListStep, +1, 0f, 0f);
    }

    private static void CheckRoute(
        OperatorNavKey key, bool radarFocused, OperatorNavAction action, int step, float dirX, float dirY)
    {
        OperatorNavRoute route = OperatorRadarNavigation.Route(key, radarFocused);
        string label = key + (radarFocused ? " with radar focus" : " without radar focus");
        Check(route.Action == action, label + ": expected " + action + ", got " + route.Action);
        Check(route.Step == step, label + ": expected step " + step + ", got " + route.Step);
        Check(route.DirX == dirX && route.DirY == dirY,
            label + ": expected direction (" + dirX + "," + dirY + "), got (" + route.DirX + "," + route.DirY + ")");
    }

    private static void RunConePickRows()
    {
        // The nearest marker inside the 60-degree cone wins over a farther one.
        Check(Pick(1f, 0f, C(40f, 0f, 0, 1), C(10f, 0f, 0, 2)) == 2,
            "A nearer on-axis marker must win over a farther one.");

        // A nearer marker at 40 degrees off the direction is outside the cone and ignored.
        float c40 = (float)Math.Cos(40.0 * Math.PI / 180.0);
        float s40 = (float)Math.Sin(40.0 * Math.PI / 180.0);
        Check(Pick(1f, 0f, C(5f * c40, 5f * s40, 0, 1), C(30f, 0f, 0, 2)) == 2,
            "A nearer marker 40 degrees off axis must be ignored for the on-axis one.");
        Check(Pick(1f, 0f, C(5f * c40, 5f * s40, 0, 1)) == -1,
            "A lone marker 40 degrees off axis must not qualify.");

        // Exactly 30 degrees is inside the cone, on either side and for the vertical directions.
        Check(Pick(1f, 0f, C(Sqrt3 * 10f, 10f, 0, 4)) == 4, "A marker at +30 degrees must qualify (right).");
        Check(Pick(1f, 0f, C(Sqrt3 * 10f, -10f, 0, 4)) == 4, "A marker at -30 degrees must qualify (right).");
        Check(Pick(0f, 1f, C(10f, Sqrt3 * 10f, 0, 6)) == 6, "A marker at 30 degrees must qualify (up).");
        Check(Pick(-1f, 0f, C(-Sqrt3 * 10f, 10f, 0, 6)) == 6, "A marker at 30 degrees must qualify (left).");
        Check(Pick(0f, -1f, C(-10f, -Sqrt3 * 10f, 0, 6)) == 6, "A marker at 30 degrees must qualify (down).");
        float c31 = (float)Math.Cos(31.0 * Math.PI / 180.0);
        float s31 = (float)Math.Sin(31.0 * Math.PI / 180.0);
        Check(Pick(1f, 0f, C(10f * c31, 10f * s31, 0, 4)) == -1, "A marker at 31 degrees must not qualify.");

        // Direction is respected: a marker behind or at the side is never picked.
        Check(Pick(1f, 0f, C(-10f, 0f, 0, 1)) == -1, "A marker behind the direction must not qualify.");
        Check(Pick(0f, 1f, C(10f, 0f, 0, 1)) == -1, "A marker 90 degrees off must not qualify.");

        // No candidates.
        Check(Pick(1f, 0f) == -1, "An empty candidate list must give -1.");
        Check(OperatorRadarNavigation.PickDirectional(0f, 0f, 1f, 0f, null, 0, 0) == -1,
            "A missing candidate buffer must give -1.");

        // A marker on another floor rank is excluded even when it is the only one in the cone.
        Check(Pick(1f, 0f, C(5f, 0f, 2, 1)) == -1, "A marker on another floor rank must be excluded.");
        Check(Pick(1f, 0f, C(5f, 0f, 2, 1), C(20f, 0f, 0, 2)) == 2,
            "A nearer marker on another floor must lose to the selected floor's marker.");

        // A marker on the origin (the current camera's own marker) is skipped.
        Check(Pick(1f, 0f, C(0f, 0f, 0, 1), C(0.25f, 0f, 0, 2)) == -1,
            "A marker at or within half a pixel of the origin must be skipped.");
        Check(Pick(1f, 0f, C(0f, 0f, 0, 1), C(12f, 0f, 0, 2)) == 2,
            "A marker on the origin must not shadow a real target.");

        // Equidistant markers go to the lower roster index, whichever order they were offered in.
        Check(Pick(1f, 0f, C(10f, 2f, 0, 5), C(10f, -2f, 0, 3)) == 3,
            "Equidistant markers must resolve to the lower roster index.");
        Check(Pick(1f, 0f, C(10f, -2f, 0, 3), C(10f, 2f, 0, 5)) == 3,
            "The roster index tie-break must not depend on candidate order.");

        // The origin is not assumed to be (0,0).
        Check(PickAt(1f, 0f, 100f, 50f, C(110f, 50f, 0, 8)) == 8, "The origin offset must be honoured.");
    }

    // Fix 2: the bodycam origin is where the radar follows the player. Vanilla parks a dead controller
    // away from its radar target, so a dead but connected player must resolve to the redirected enemy,
    // else the corpse, else the place of death; only a live player resolves to its own transform.
    private static void RunFollowSourceRows()
    {
        Check(OperatorRadarNavigation.ResolveFollowSource(false, false, false) == FollowPositionSource.LiveTransform,
            "A live player must follow its own transform.");
        Check(OperatorRadarNavigation.ResolveFollowSource(false, true, true) == FollowPositionSource.LiveTransform,
            "A live player must follow its own transform even with stale redirect or body state.");
        Check(OperatorRadarNavigation.ResolveFollowSource(true, true, true) == FollowPositionSource.RedirectedEnemy,
            "A dead player redirected to an enemy must resolve to that enemy, not its parked transform.");
        Check(OperatorRadarNavigation.ResolveFollowSource(true, true, false) == FollowPositionSource.RedirectedEnemy,
            "A dead player redirected to an enemy without a corpse must resolve to the enemy.");
        Check(OperatorRadarNavigation.ResolveFollowSource(true, false, true) == FollowPositionSource.DeadBody,
            "A dead player with an active corpse must resolve to the corpse.");
        Check(OperatorRadarNavigation.ResolveFollowSource(true, false, false) == FollowPositionSource.PlaceOfDeath,
            "A dead player with no enemy or active corpse must resolve to the place of death.");

        // The pick follows the resolved position: a candidate right of the corpse is hit, while the same
        // candidate seen from the parked live transform (far to its left, off axis) is not.
        RadarPickCandidate target = C(60f, 0f, 0, 1);
        float corpseX = 50f, corpseY = 0f, parkedX = 0f, parkedY = 400f;
        Check(PickAt(1f, 0f, corpseX, corpseY, target) == 1,
            "A pick from the resolved corpse position must find the marker beside it.");
        Check(PickAt(1f, 0f, parkedX, parkedY, target) == -1,
            "Premise: the same pick from the parked transform finds nothing, so the origin choice matters.");
    }

    // The schematic texture is 2048x864 but the monitor stretches it into a 634.4x468 rectangle, so a pick
    // must measure in display space. Texture delta (100,50) is 26.6 degrees in the texture and ~41 on screen.
    private static void RunDisplaySpaceRows()
    {
        const float TexW = 2048f, TexH = 864f, DispW = 634.4f, DispH = 468f;

        OperatorRadarNavigation.ToDisplay(2048f, 864f, TexW, TexH, DispW, DispH, out float fx, out float fy);
        Check(Math.Abs(fx - DispW) < 1e-3f && Math.Abs(fy - DispH) < 1e-3f,
            "The texture's far corner must map onto the displayed rectangle's far corner.");
        OperatorRadarNavigation.ToDisplay(1024f, 432f, TexW, TexH, DispW, DispH, out fx, out fy);
        Check(Math.Abs(fx - DispW / 2f) < 1e-3f && Math.Abs(fy - DispH / 2f) < 1e-3f,
            "The texture centre must map onto the displayed rectangle's centre.");

        // Texture-space angle 26.6 degrees would qualify; on screen it is ~41 degrees and must be rejected.
        RadarPickCandidate raw = C(100f, 50f, 0, 1);
        Check(PickAt(1f, 0f, 0f, 0f, raw) == 1, "Premise: the raw texture delta (100,50) lies inside the cone.");
        RadarPickCandidate shown = Display(100f, 50f, 0, 1);
        Check(PickAt(1f, 0f, 0f, 0f, shown) == -1,
            "A marker at texture delta (100,50) must be rejected by the Right cone once shown at 634.4x468.");

        // Texture-space nearest differs from display-space nearest. A = (220,0) is 220 away in the texture and
        // 68 on screen; B = (210,60) is 218 away in the texture (nearer) but 73 on screen (farther), and still
        // inside the Right cone both ways. Raw pixels would pick B; the displayed rectangle picks A.
        Check(PickAt(1f, 0f, 0f, 0f, C(220f, 0f, 0, 1), C(210f, 60f, 0, 2)) == 2,
            "Premise: B is the nearest candidate in raw texture pixels.");
        Check(PickAt(1f, 0f, 0f, 0f, Display(220f, 0f, 0, 1), Display(210f, 60f, 0, 2)) == 1,
            "The display-space nearest candidate must win, not the texture-space nearest.");
    }

    private static RadarPickCandidate Display(float textureDx, float textureDy, int rank, int roster)
    {
        OperatorRadarNavigation.ToDisplay(textureDx, textureDy, 2048f, 864f, 634.4f, 468f, out float x, out float y);
        return C(x, y, rank, roster);
    }

    private static RadarPickCandidate C(float x, float y, int rank, int roster) =>
        new RadarPickCandidate(x, y, rank, roster);

    // Selected floor rank in these rows is 0; rank 2 marks "another floor".
    private static int Pick(float dirX, float dirY, params RadarPickCandidate[] candidates) =>
        PickAt(dirX, dirY, 0f, 0f, candidates);

    private static int PickAt(
        float dirX, float dirY, float originX, float originY, params RadarPickCandidate[] candidates) =>
        OperatorRadarNavigation.PickDirectional(originX, originY, dirX, dirY, candidates, candidates.Length, 0);

    private static void RunListStepRows()
    {
        // PageUp is the previous feed and wraps from the first to the last; PageDown wraps the other way.
        Check(StepFor(OperatorNavKey.PageUp, 0, 5) == 4, "PageUp from the first feed must wrap to the last.");
        Check(StepFor(OperatorNavKey.PageDown, 4, 5) == 0, "PageDown from the last feed must wrap to the first.");
        Check(StepFor(OperatorNavKey.PageUp, 3, 5) == 2, "PageUp must step to the previous feed.");
        Check(StepFor(OperatorNavKey.PageDown, 1, 5) == 2, "PageDown must step to the next feed.");

        // The arrows share the same list: Up/Left go back, Down/Right go forward.
        Check(StepFor(OperatorNavKey.Up, 0, 5) == 4 && StepFor(OperatorNavKey.Left, 0, 5) == 4,
            "Up and Left must step back with wrap.");
        Check(StepFor(OperatorNavKey.Down, 4, 5) == 0 && StepFor(OperatorNavKey.Right, 4, 5) == 0,
            "Down and Right must step forward with wrap.");

        // Edge counts: one feed stays put, an empty roster yields no index.
        Check(StepFor(OperatorNavKey.PageUp, 0, 1) == 0 && StepFor(OperatorNavKey.PageDown, 0, 1) == 0,
            "A one-feed roster must keep its only feed.");
        Check(StepFor(OperatorNavKey.PageUp, 0, 0) == -1 && StepFor(OperatorNavKey.PageDown, 0, 0) == -1,
            "An empty roster must not produce a feed index.");
        Check(OperatorRadarNavigation.StepIndex(0, 0, 3) == 1, "A zero delta must step forward like the list always did.");

        // Floor steps: PageUp is the higher floor, PageDown the lower one.
        Check(OperatorRadarNavigation.Route(OperatorNavKey.PageUp, true).Step > 0,
            "PageUp with radar focus must step to the higher floor.");
        Check(OperatorRadarNavigation.Route(OperatorNavKey.PageDown, true).Step < 0,
            "PageDown with radar focus must step to the lower floor.");
    }

    private static int StepFor(OperatorNavKey key, int current, int count)
    {
        OperatorNavRoute route = OperatorRadarNavigation.Route(key, false);
        Check(route.Action == OperatorNavAction.ListStep, key + " without radar focus must be a list step.");
        return OperatorRadarNavigation.StepIndex(current, route.Step, count);
    }
}
