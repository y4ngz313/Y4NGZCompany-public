using System;
using Y4NGZCompany.Facility.Interior.Placement;

namespace TileHorizontalBasisChecks
{
    /// <summary>
    /// Headless checks for the yaw-only tile basis behind TileClearanceGrid. The rotated tile
    /// axes are hand-built here the way Unity would produce them (left-handed, Y up, yaw about
    /// +Y clockwise from above), which is exactly why the math takes raw components.
    /// </summary>
    internal static class Program
    {
        private const float Tolerance = 1e-4f;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("identity tile keeps +Z forward", IdentityTileKeepsForward);
            Run("yaw-only tile keeps its yaw", YawOnlyTileKeepsItsYaw);
            Run("tile pitched 90 degrees (forward points down) falls back to the up axis", PitchedTileFallsBackToUp);
            Run("tile pitched 90 degrees the other way keeps the same floor line", PitchedTileOtherWayKeepsFloorLine);
            Run("tile pitched 90 and yawed keeps the yaw", PitchedAndYawedTileKeepsYaw);
            Run("tile rolled 90 degrees keeps forward", RolledTileKeepsForward);
            Run("mildly pitched tile keeps forward's floor direction", MildPitchKeepsForwardDirection);
            Run("degenerate forward and up use the right axis", DegenerateForwardAndUpUseRight);

            if (_failed == 0)
            {
                Console.WriteLine($"Tile horizontal basis checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Tile horizontal basis checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static bool IdentityTileKeepsForward()
        {
            return Resolve(
                forward: (0f, 0f, 1f), up: (0f, 1f, 0f), right: (1f, 0f, 0f),
                expectedX: 0f, expectedZ: 1f, expectedYaw: 0f);
        }

        private static bool YawOnlyTileKeepsItsYaw()
        {
            // 90-degree yaw: forward -> +X, right -> -Z.
            return Resolve(
                forward: (1f, 0f, 0f), up: (0f, 1f, 0f), right: (0f, 0f, -1f),
                expectedX: 1f, expectedZ: 0f, expectedYaw: 90f);
        }

        private static bool PitchedTileFallsBackToUp()
        {
            // Pitch +90 about X: forward -> -Y, up -> +Z. The floor line is still +Z.
            return Resolve(
                forward: (0f, -1f, 0f), up: (0f, 0f, 1f), right: (1f, 0f, 0f),
                expectedX: 0f, expectedZ: 1f, expectedYaw: 0f);
        }

        private static bool PitchedTileOtherWayKeepsFloorLine()
        {
            // Pitch -90 about X: forward -> +Y, up -> -Z. The floor line flips to -Z (yaw 180).
            return Resolve(
                forward: (0f, 1f, 0f), up: (0f, 0f, -1f), right: (1f, 0f, 0f),
                expectedX: 0f, expectedZ: -1f, expectedYaw: 180f);
        }

        private static bool PitchedAndYawedTileKeepsYaw()
        {
            // Yaw 90 then pitch 90: forward -> -Y, up -> +X, right -> -Z.
            return Resolve(
                forward: (0f, -1f, 0f), up: (1f, 0f, 0f), right: (0f, 0f, -1f),
                expectedX: 1f, expectedZ: 0f, expectedYaw: 90f);
        }

        private static bool RolledTileKeepsForward()
        {
            // Roll 90 about Z: right -> +Y, up -> -X, forward unchanged.
            return Resolve(
                forward: (0f, 0f, 1f), up: (-1f, 0f, 0f), right: (0f, 1f, 0f),
                expectedX: 0f, expectedZ: 1f, expectedYaw: 0f);
        }

        private static bool MildPitchKeepsForwardDirection()
        {
            // Pitch 30 about X: forward = (0, -0.5, 0.866), still comfortably horizontal.
            return Resolve(
                forward: (0f, -0.5f, 0.8660254f), up: (0f, 0.8660254f, 0.5f), right: (1f, 0f, 0f),
                expectedX: 0f, expectedZ: 1f, expectedYaw: 0f);
        }

        private static bool DegenerateForwardAndUpUseRight()
        {
            // Not a real rotation, but the fallback chain must still close: right = +X gives forward -Z...
            // Cross((1,0,0), worldUp) = (0,0,1) in Unity's left-handed convention, so forward is +Z.
            bool ok = TileHorizontalBasisMath.TryResolveHorizontalForward(
                0f, 1f, 0f,
                0f, 1f, 0f,
                1f, 0f, 0f,
                out float x,
                out float z);
            return ok && Near(x, 0f) && Near(z, 1f) && Near(TileHorizontalBasisMath.YawDegrees(x, z), 0f);
        }

        private static bool Resolve(
            (float x, float y, float z) forward,
            (float x, float y, float z) up,
            (float x, float y, float z) right,
            float expectedX,
            float expectedZ,
            float expectedYaw)
        {
            bool ok = TileHorizontalBasisMath.TryResolveHorizontalForward(
                forward.x, forward.y, forward.z,
                up.x, up.y, up.z,
                right.x, right.y, right.z,
                out float x,
                out float z);
            if (!ok)
            {
                Console.Error.WriteLine("  resolve reported no horizontal axis");
                return false;
            }

            float yaw = TileHorizontalBasisMath.YawDegrees(x, z);
            bool pass = Near(x, expectedX) && Near(z, expectedZ) && NearAngle(yaw, expectedYaw);
            if (!pass)
                Console.Error.WriteLine($"  got forward=({x:0.000},{z:0.000}) yaw={yaw:0.0}; expected ({expectedX:0.000},{expectedZ:0.000}) yaw={expectedYaw:0.0}");
            return pass;
        }

        private static bool Near(float actual, float expected)
        {
            return Math.Abs(actual - expected) <= Tolerance;
        }

        private static bool NearAngle(float actual, float expected)
        {
            float delta = Math.Abs(actual - expected) % 360f;
            return Math.Min(delta, 360f - delta) <= 0.01f;
        }

        private static void Run(string name, Func<bool> check)
        {
            bool pass;
            try
            {
                pass = check();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"  {ex.GetType().Name}: {ex.Message}");
                pass = false;
            }

            if (pass)
            {
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            else
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}");
            }
        }
    }
}
