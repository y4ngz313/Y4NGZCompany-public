using System;
using Y4NGZCompany.Contracts.Whistleblower;
using static Checks;

internal static class Program
{
    private static bool Clear(float ax, float az, float bx, float bz, float px, float pz)
        => WhistleblowerFugitivePolicy.SegmentClearsPlayer(ax, 0, az, bx, 0, bz, px, 0, pz);

    private static void Main()
    {
        Check("Open corridor away from pursuer", Clear(0, 0, 0, 6, 0, -3));
        Check("Do not run through a player blocking a doorway", !Clear(0, 0, 0, 6, 0, 3));
        Check("Safe endpoint alone is insufficient", !Clear(0, 0, 10, 0, 5, 0));
        Check("A close pursuer does not prohibit moving away", Clear(0, 0, 0, 6, 0, -0.5f));
        Check("A close pursuer does prohibit running through them", !Clear(0, 0, 0, -6, 0, -0.5f));
        Check("Escape sideways out of melee range", Clear(0, 0, 6, 0, 0, -0.5f));
        Check("Maintain clearance when rounding a player", Clear(0, 0, 6, 0, 3, 2));
        Check("Reject shaving the player's collision space", !Clear(0, 0, 6, 0, 3, 1));
        Check("A second player can block the route even when the pursuer cannot",
            Clear(0, 0, 0, 6, 0, -3) && !Clear(0, 0, 0, 6, 0, 4));
        Check("Check every leg of a bent route",
            Clear(0, 0, 0, 4, 3, 4) && !Clear(0, 4, 6, 4, 3, 4));
        Check("Crew on another floor do not block this floor",
            WhistleblowerFugitivePolicy.SegmentClearsPlayer(0, 0, 0, 0, 0, 6, 0, 4, 3));
        Check("Stairs use height at the nearest point",
            !WhistleblowerFugitivePolicy.SegmentClearsPlayer(0, 0, 0, 0, 4, 6, 0, 2, 3));
        Check("Zero length segments are finite", Clear(0, 0, 0, 0, 0, 0));
        Check("Left punch contact is V6 frame 13 of 24 on the 0.8 s clip at 1x playback",
            Math.Abs(WhistleblowerFugitivePolicy.PunchContactTime(true, 0.8f, 1f) - 0.43333f) < 1e-4f);
        Check("Right punch contact is V6 frame 11 of 24 on the 0.8 s clip at 1x playback",
            Math.Abs(WhistleblowerFugitivePolicy.PunchContactTime(false, 0.8f, 1f) - 0.36667f) < 1e-4f);
        Check("Changing playback speed scales V6 contact (frame 11 of 24) with the clip",
            Math.Abs(WhistleblowerFugitivePolicy.PunchContactTime(false, 0.8f, 2f) - 0.18333f) < 1e-4f);
        // Coordinate transforms should not change which doorway is blocked.
        for (int i = 0; i < 36; i++)
        {
            double angle = i * Math.PI / 18;
            float x = (float)Math.Cos(angle), z = (float)Math.Sin(angle);
            Check("Rotated and translated doorway " + i,
                !Clear(30, -12, 30 + 6*x, -12 + 6*z, 30 + 3*x, -12 + 3*z));
            Check("Rotated and translated retreat " + i,
                Clear(30, -12, 30 + 6*x, -12 + 6*z, 30 - x, -12 - z));
        }
        Console.WriteLine("Whistleblower fugitive geometry checks passed: " + Checks.Passed);
    }
}
