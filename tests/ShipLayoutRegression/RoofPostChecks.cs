using System;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    internal static class RoofPostChecks
    {
        internal static void Run()
        {
            int failed = 0;
            failed += RunRow("CheckRoofPostRaisesOneStoreyForTwoStoryLayouts", CheckRoofPostRaisesOneStoreyForTwoStoryLayouts);
            failed += RunRow("CheckRoofPostReapplyIsIdempotentAndVanillaRestores", CheckRoofPostReapplyIsIdempotentAndVanillaRestores);
            if (failed > 0)
            {
                throw new InvalidOperationException($"Roof post regression checks failed ({failed} of 2 rows).");
            }

            Console.WriteLine("Roof post regression checks passed (2 rows).");
        }

        private static int RunRow(string rowName, Action row)
        {
            try
            {
                row();
                return 0;
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine("FAIL " + ex.Message);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + rowName + ": " + ex.GetType().Name + ": " + ex.Message);
            }

            return 1;
        }

        private static void CheckRoofPostRaisesOneStoreyForTwoStoryLayouts()
        {
            const string row = nameof(CheckRoofPostRaisesOneStoreyForTwoStoryLayouts);
            AssertLocalRaise(ShipLayoutType.TwoStory, 5f, row);
            AssertLocalRaise(ShipLayoutType.WiderAndTwoStory, 5f, row);
            AssertLocalRaise(ShipLayoutType.Vanilla, 0f, row);
            AssertLocalRaise(ShipLayoutType.Wider, 0f, row);

            var baseline = new TwoStoryRoofPostBaseline();
            baseline.Observe(new object(), 0f, 0f, 0f);
            AssertTarget(baseline, ShipLayoutType.TwoStory, 0f, 5f, 0f, row);
            AssertTarget(baseline, ShipLayoutType.WiderAndTwoStory, 0f, 5f, 0f, row);
        }

        private static void CheckRoofPostReapplyIsIdempotentAndVanillaRestores()
        {
            const string row = nameof(CheckRoofPostReapplyIsIdempotentAndVanillaRestores);
            var baseline = new TwoStoryRoofPostBaseline();
            var postA = new object();
            baseline.Observe(postA, 0f, 0f, 0f);
            AssertTarget(baseline, ShipLayoutType.TwoStory, 0f, 5f, 0f, row);

            baseline.Observe(postA, 0f, 5f, 0f);
            AssertTarget(baseline, ShipLayoutType.WiderAndTwoStory, 0f, 5f, 0f, row);
            AssertTarget(baseline, ShipLayoutType.Vanilla, 0f, 0f, 0f, row);

            var postB = new object();
            baseline.Observe(postB, 1f, 2f, 3f);
            AssertTarget(baseline, ShipLayoutType.TwoStory, 1f, 7f, 3f, row);
        }

        private static void AssertLocalRaise(ShipLayoutType layout, float expected, string row)
        {
            float actual = TwoStoryRoofPost.LocalRaiseFor(layout);
            if (actual != expected)
                throw new InvalidOperationException($"{row}: {layout} local raise expected {expected:F3}, actual {actual:F3}.");
        }

        private static void AssertTarget(
            TwoStoryRoofPostBaseline baseline, ShipLayoutType layout,
            float expectedX, float expectedY, float expectedZ, string row)
        {
            baseline.TargetFor(layout, out float x, out float y, out float z);
            if (x != expectedX || y != expectedY || z != expectedZ)
            {
                throw new InvalidOperationException(
                    $"{row}: {layout} target expected ({expectedX:F3}, {expectedY:F3}, {expectedZ:F3}), actual ({x:F3}, {y:F3}, {z:F3}).");
            }
        }
    }
}
