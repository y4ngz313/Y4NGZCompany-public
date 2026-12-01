using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1305 J3 (R32): a hold faces the room. The eye-ray measurement is Unity-bound (the native Patrol
// rows drive it); these rows drive the production picker over the clearances it hands over.
static class HoldLookChecks
{
    internal static void Run(Action<bool, string> check)
    {
        float[] corner = { .8f, 6f, .5f };
        check(BlacksiteIdlePolicy.FirstClearLook(corner, corner.Length, 0, 1) == 1,
            "#1305 J3 (a): a corner look whose eye ray stops at 0.8 m is refused and the sweep takes the next clear look");
        check(BlacksiteIdlePolicy.FirstClearLook(corner, corner.Length, 2, 1) == 1,
            "#1305 J3 (a): the refusal walk from the last target wraps round to the next clear look");
        float[] seeded = { .8f, 6f, 6f };
        check(BlacksiteIdlePolicy.FirstClearLook(seeded, seeded.Length, 0, 2) == 2,
            "#1305 J3 (a): the refusal walks the member's own seeded stride, not the list order");
        float[] closed = { .8f, 1.2f, .5f };
        check(BlacksiteIdlePolicy.FirstClearLook(closed, closed.Length, 1, 1) == -1,
            "#1305 J3 (a): with every look within 2 m of a surface the sweep has no target and turns to the room side");
        float[] standOn = { 0f, 3f };
        check(BlacksiteIdlePolicy.FirstClearLook(standOn, standOn.Length, 0, 1) == 1,
            "#1305 J3 (a): a target the member stands on (0 m) is never a look");
        float[] edge = { 1.99f, 2f };
        check(BlacksiteIdlePolicy.FirstClearLook(edge, edge.Length, 0, 1) == 1,
            "#1305 J3 (a): an eye ray of 2 m is a clear look and one just short of it is refused");
    }
}
