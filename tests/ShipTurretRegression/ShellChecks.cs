using System;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1760 W15-A rows R1-R5: the shell's flight (ShipTurretShell) every peer reads as one arc. Vanilla's gravity is
    // (0, -9.81, 0); the shell takes it as a parameter, so the rows pass it in.
    internal static class ShellChecks
    {
        private static readonly Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        private static readonly Vector3 Level = new Vector3(1f, 0f, 0f);
        private static readonly Vector3 Origin = new Vector3(0f, 0f, 0f);

        // The point a level shot reaches after the given metres of travel along its aim.
        private static Vector3 LevelPoint(float metresAlong)
        {
            return ShipTurretShell.PositionAt(Origin, Level, Gravity, metresAlong / ShipTurretShell.MuzzleSpeedMetresPerSecond);
        }

        // The operator aims over beyond the flat stretch: no drop for the first 30 m, about 1.26 m at 50 m, about 5 m
        // (the blast radius) at 70 m. The bounds catch a gravity-scale or flat-travel regression, not the third decimal.
        internal static void ShellStaysFlatThenDrops()
        {
            Vector3 flat = LevelPoint(25f);
            Check.Near(25f, flat.x, 1e-3f, "25 m of travel is 25 m along the aim");
            Check.That(Math.Abs(flat.y) < 1e-4f, "a level shot has not dropped at 25 m (inside the flat 30 m): y = " + flat.y);

            Vector3 mid = LevelPoint(50f);
            Check.Near(50f, mid.x, 1e-3f, "the path along a level aim keeps its forward travel while it drops");
            Check.That(mid.y < -1f && mid.y > -1.5f, "a level shot is between 1 m and 1.5 m below the aim line at 50 m (expected ~1.26 m): y = " + mid.y);

            Vector3 far = LevelPoint(70f);
            Check.That(far.y < -4.5f && far.y > -5.5f, "a level shot has dropped about 5 m, the blast radius, at 70 m: y = " + far.y);

            float previous = 0f;
            for (int metres = 0; metres <= 150; metres += 5)
            {
                float y = LevelPoint(metres).y;
                Check.That(y <= previous + 1e-5f, "a level shot never rises: at " + metres + " m y = " + y + " after " + previous);
                previous = y;
            }
        }

        internal static void ShellPathIsDeterministicNormalisedAndClampsNegativeTime()
        {
            var origin = new Vector3(4f, 7f, -2f);
            var aim = new Vector3(0.3f, 0.2f, -0.9f);
            foreach (float seconds in new[] { 0f, 0.3f, 0.48f, 1.1f, 3.9f })
                Check.That(ShipTurretShell.PositionAt(origin, aim, Gravity, seconds) == ShipTurretShell.PositionAt(origin, aim, Gravity, seconds),
                    "the same inputs must give the identical position at " + seconds + " s (host and peers read one arc)");

            Vector3 unit = ShipTurretShell.PositionAt(Origin, Level, Gravity, 0.4f);
            Vector3 scaled = ShipTurretShell.PositionAt(Origin, new Vector3(3f, 0f, 0f), Gravity, 0.4f);
            Check.Near(unit.x, scaled.x, 1e-3f, "a longer direction vector flies at the same muzzle speed");

            Check.That(ShipTurretShell.PositionAt(origin, aim, Gravity, -1f) == origin, "a negative time reads as the launch");
            Check.That(ShipTurretShell.PositionAt(origin, aim, Gravity, float.NaN) == origin, "a NaN time reads as the launch");
        }

        // The shell ends at 150 m of path travel or 4 s, whichever comes first.
        internal static void LifetimeEndsAtTheTravelCapOrTheFuse()
        {
            float level = ShipTurretShell.LifetimeSeconds(Level, Gravity);
            Check.That(level > 0f && level < ShipTurretShell.MaxFlightSeconds,
                "a level shot reaches 150 m of path travel before the 4 s fuse: lifetime " + level);
            Check.Near(ShipTurretShell.MaxTravelMetres, PathTravel(Level, Gravity, level), 0.01f,
                "a level shot's path is 150 m long at the end of its lifetime");

            // Without gravity the path is straight: 150 m at the muzzle speed is 2.4 s.
            float straight = ShipTurretShell.LifetimeSeconds(Level, new Vector3(0f, 0f, 0f));
            Check.Near(ShipTurretShell.MaxTravelMetres / ShipTurretShell.MuzzleSpeedMetresPerSecond, straight, 0.01f,
                "a gravity-free shot flies 150 m in 150 / muzzle speed seconds");

            // Straight up the shell slows, turns and falls back within the fuse; its path never reaches 150 m, so the fuse binds.
            var up = new Vector3(0f, 1f, 0f);
            float vertical = ShipTurretShell.LifetimeSeconds(up, Gravity);
            Check.Equal(ShipTurretShell.MaxFlightSeconds, vertical, "a shot fired straight up ends on the 4 s fuse");
            Check.That(PathTravel(up, Gravity, vertical) <= ShipTurretShell.MaxTravelMetres + 0.01f,
                "the fuse-bound shot's path stays within the travel cap");

            // A shot driven into the ground by gravity covers its 150 m sooner than a level one.
            float down = ShipTurretShell.LifetimeSeconds(new Vector3(0f, -1f, 0f), Gravity);
            Check.That(down < level, "a downward shot reaches the travel cap sooner than a level one: " + down + " vs " + level);

            foreach (Vector3 aim in new[] { Level, up, new Vector3(0.6f, 0.3f, -0.74f) })
            {
                float lifetime = ShipTurretShell.LifetimeSeconds(aim, Gravity);
                Check.That(lifetime > 0f && lifetime <= ShipTurretShell.MaxFlightSeconds, "lifetime stays within (0, fuse]: " + lifetime);
                Check.That(PathTravel(aim, Gravity, lifetime) <= ShipTurretShell.MaxTravelMetres + 0.01f, "the path never exceeds the travel cap");
            }
        }

        // The host sweeps and every peer samples steps StepTime(i, lifetime): they must never pass the lifetime nor leave a
        // sliver step at its end.
        internal static void StepTimesNeverOvershootTheLifetime()
        {
            foreach (float lifetime in new[] { 0.1f, 0.1005f, 0.1999f, 2.3456f, ShipTurretShell.MaxFlightSeconds })
            {
                float previous = 0f;
                int index = 0;
                while (true)
                {
                    float t = ShipTurretShell.StepTime(index, lifetime);
                    Check.That(t >= previous && t <= lifetime, "step " + index + " of " + lifetime + " s is " + t + ": it must not go back or pass the lifetime");
                    if (t == lifetime)
                        break;
                    previous = t;
                    index++;
                    Check.That(index < 1000, "the steps of a " + lifetime + " s flight must reach its end");
                }

                float lastStep = lifetime - previous;
                Check.That(lastStep >= ShipTurretShell.StepSeconds * 0.01f,
                    "the last step of a " + lifetime + " s flight must not be a sliver: " + lastStep + " s");
            }
        }

        // A client's shell starts where the host's clock says it is: never before the launch, never past the burst. The
        // subtraction stays in double: a float launch time would lose it at this magnitude.
        internal static void ElapsedOnArrivalClampsToTheFlight()
        {
            Check.Equal(2f, ShipTurretShell.ElapsedOnArrival(105d, 100d, 2f), "a result arriving after the burst reads as the whole flight");
            Check.Equal(0f, ShipTurretShell.ElapsedOnArrival(99d, 100d, 2f), "a result stamped in the future reads as the launch");
            Check.Equal(0f, ShipTurretShell.ElapsedOnArrival(100d, 100d, 2f), "a result arriving at the launch reads as the launch");
            Check.Near(0.5f, ShipTurretShell.ElapsedOnArrival(100.5d, 100d, 2f), 1e-6f, "a result arriving mid-flight reads its elapsed time");
            Check.Equal(0f, ShipTurretShell.ElapsedOnArrival(100d, 100d, 0f), "a zero-flight shell has no elapsed time");
            Check.Equal(0f, ShipTurretShell.ElapsedOnArrival(double.NaN, 100d, 2f), "a NaN server time reads as the launch");

            const double launch = 123456.789012d;
            Check.Near(0.25f, ShipTurretShell.ElapsedOnArrival(launch + 0.25d, launch, 2f), 1e-4f,
                "a quarter second after a launch at 123456.789 s reads as 0.25 s");
        }

        // The polyline length the host sweeps: chords between StepTime points up to the lifetime.
        private static float PathTravel(Vector3 aim, Vector3 gravity, float lifetime)
        {
            Vector3 previous = Origin;
            double travelled = 0d;
            for (int i = 1; ; i++)
            {
                float t = ShipTurretShell.StepTime(i, lifetime);
                Vector3 next = ShipTurretShell.PositionAt(Origin, aim, gravity, t);
                double dx = next.x - previous.x;
                double dy = next.y - previous.y;
                double dz = next.z - previous.z;
                travelled += Math.Sqrt(dx * dx + dy * dy + dz * dz);
                previous = next;
                if (t >= lifetime)
                    return (float)travelled;
            }
        }
    }
}
