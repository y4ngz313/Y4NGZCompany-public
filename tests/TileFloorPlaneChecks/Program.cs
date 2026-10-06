using System;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Interior.Placement;

namespace TileFloorPlaneChecks
{
    /// <summary>
    /// Headless checks for the dominant-floor-plane vote behind TileFloorPlane (#766). The
    /// samples are hand-built the way a 5x5 ray grid over a tile would report them: mostly
    /// floor, with a cluster of hits on whatever prop happens to occupy part of the tile.
    /// </summary>
    internal static class Program
    {
        private const float Tol = TileFloorPlaneMath.PlaneToleranceMeters;
        private const float Above = TileFloorPlaneMath.AboveFloorToleranceMeters;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("flat floor resolves to its mean height", FlatFloorResolvesToMean);
            Run("garage: car roof cluster loses to the floor majority", CarRoofLosesToFloor);
            Run("car roof hit is above the plane, floor hit is not", CarRoofIsAbovePlane);
            Run("tie between floor and prop top goes to the lower plane", TieGoesToLowerPlane);
            Run("a pit below the floor is not 'above the plane'", PitIsNotAbovePlane);
            Run("too few hits yields no plane", TooFewHitsYieldNoPlane);
            Run("NaN samples are ignored", NanSamplesAreIgnored);
            Run("the winning band averages only its own members", BandAveragesOwnMembers);
            Run("step within the above-floor tolerance is still floor", StepWithinToleranceIsFloor);

            if (_failed == 0)
            {
                Console.WriteLine($"Tile floor plane checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Tile floor plane checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static bool FlatFloorResolvesToMean()
        {
            var hits = Repeat(-212.34f, 25);
            return Resolve(hits, out float y) && Near(y, -212.34f);
        }

        private static bool CarRoofLosesToFloor()
        {
            // 25 rays: 17 on the garage floor, 8 on the car (roof + bonnet).
            var hits = new List<float>();
            hits.AddRange(Repeat(-212.34f, 17));
            hits.AddRange(Repeat(-210.70f, 5));
            hits.AddRange(Repeat(-211.30f, 3));
            return Resolve(hits, out float y) && Near(y, -212.34f);
        }

        private static bool CarRoofIsAbovePlane()
        {
            const float plane = -212.34f;
            return TileFloorPlaneMath.IsAboveFloorPlane(-210.70f, plane, Above)
                   && !TileFloorPlaneMath.IsAboveFloorPlane(-212.30f, plane, Above);
        }

        private static bool TieGoesToLowerPlane()
        {
            var hits = new List<float>();
            hits.AddRange(Repeat(0f, 6));
            hits.AddRange(Repeat(1.0f, 6));
            return Resolve(hits, out float y) && Near(y, 0f);
        }

        private static bool PitIsNotAbovePlane()
        {
            return !TileFloorPlaneMath.IsAboveFloorPlane(-2.0f, 0f, Above);
        }

        private static bool TooFewHitsYieldNoPlane()
        {
            var hits = Repeat(0f, TileFloorPlaneMath.MinimumVotes - 1);
            return !Resolve(hits, out _);
        }

        private static bool NanSamplesAreIgnored()
        {
            var hits = new List<float>(Repeat(3.5f, 5)) { float.NaN, float.PositiveInfinity };
            return Resolve(hits, out float y) && Near(y, 3.5f);
        }

        private static bool BandAveragesOwnMembers()
        {
            // Floor jitter of a few centimetres averages; the crate at +0.9 never joins the mean.
            var hits = new List<float> { 0.00f, 0.02f, -0.02f, 0.01f, 0.04f, 0.9f, 0.9f };
            return Resolve(hits, out float y) && Near(y, 0.01f, 0.02f);
        }

        private static bool StepWithinToleranceIsFloor()
        {
            return !TileFloorPlaneMath.IsAboveFloorPlane(0.30f, 0f, Above);
        }

        private static bool Resolve(IReadOnlyList<float> hits, out float y)
        {
            return TileFloorPlaneMath.TryResolveDominantFloorY(hits, Tol, TileFloorPlaneMath.MinimumVotes, out y);
        }

        private static List<float> Repeat(float value, int count)
        {
            var list = new List<float>(count);
            for (int i = 0; i < count; i++) list.Add(value);
            return list;
        }

        private static bool Near(float actual, float expected, float tolerance = 1e-3f)
        {
            return Math.Abs(actual - expected) <= tolerance;
        }

        private static void Run(string name, Func<bool> check)
        {
            bool ok;
            try { ok = check(); }
            catch (Exception ex)
            {
                ok = false;
                Console.Error.WriteLine($"  exception: {ex.Message}");
            }

            if (ok) { _passed++; Console.WriteLine($"PASS {name}"); }
            else { _failed++; Console.Error.WriteLine($"FAIL {name}"); }
        }
    }
}
