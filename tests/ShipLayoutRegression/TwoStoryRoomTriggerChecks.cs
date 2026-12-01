using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    internal static class TwoStoryRoomTriggerChecks
    {
        // HangarShip/ReverbTriggers sits at this HangarShip-local position in the vanilla ship scene, with identity
        // rotation and scale (LeavingShipTriggers and HorizontalTriggers below it are identity, and every
        // trigger is a unit BoxCollider), so a trigger's HangarShip-local box is its table pose plus this offset.
        private const float ReverbTriggersLocalX = -6.330166f;
        private const float ReverbTriggersLocalZ = -6.6184216f;
        private const float MaxLadderFootGapMeters = 1.5f;
        private const string HorizontalTriggers = "ReverbTriggers/LeavingShipTriggers/HorizontalTriggers/";

        private static readonly ShipLayoutType[] TwoStoryLayouts = { ShipLayoutType.TwoStory, ShipLayoutType.WiderAndTwoStory };

        // Each ladder and the ship-exit trigger (isShipRoom=0) that clears isInHangarShipRoom at its foot.
        private static readonly (string Ladder, string ExitTrigger)[] LadderExits =
        {
            (TwoStoryRoomTriggers.FrontLadderPath, HorizontalTriggers + "LeavingShip (4)"),
            (TwoStoryRoomTriggers.RearLadderPath, HorizontalTriggers + "LeavingShip (3)"),
        };

        internal static void Run()
        {
            int failed = 0;
            failed += RunRow("CheckTwoStoryLayoutsSetTheSameRoomTriggersAbsolutely", CheckTwoStoryLayoutsSetTheSameRoomTriggersAbsolutely);
            failed += RunRow("CheckWiderTwoStoryLadderShortUsesWiderCatwalkYaw", CheckWiderTwoStoryLadderShortUsesWiderCatwalkYaw);
            failed += RunRow("CheckEachTwoStoryLadderHasAShipExitTriggerAtItsFoot", CheckEachTwoStoryLadderHasAShipExitTriggerAtItsFoot);
            if (failed > 0)
            {
                throw new InvalidOperationException($"Two-story room trigger regression checks failed ({failed} of 3 rows).");
            }

            Console.WriteLine("Two-story room trigger regression checks passed (3 rows).");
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

        private static void CheckTwoStoryLayoutsSetTheSameRoomTriggersAbsolutely()
        {
            const string row = nameof(CheckTwoStoryLayoutsSetTheSameRoomTriggersAbsolutely);
            HashSet<string> twoStory = PathSet(ShipLayoutType.TwoStory, row);
            HashSet<string> combo = PathSet(ShipLayoutType.WiderAndTwoStory, row);
            if (!twoStory.SetEquals(combo))
            {
                var onlyTwoStory = new HashSet<string>(twoStory, StringComparer.Ordinal);
                onlyTwoStory.ExceptWith(combo);
                var onlyCombo = new HashSet<string>(combo, StringComparer.Ordinal);
                onlyCombo.ExceptWith(twoStory);
                throw new InvalidOperationException(
                    $"{row}: TwoStory and WiderAndTwoStory set different triggers; only TwoStory=[{string.Join(", ", onlyTwoStory)}] " +
                    $"only WiderAndTwoStory=[{string.Join(", ", onlyCombo)}].");
            }

            AssertNoRows(ShipLayoutType.Vanilla, row);
            AssertNoRows(ShipLayoutType.Wider, row);
        }

        private static void CheckWiderTwoStoryLadderShortUsesWiderCatwalkYaw()
        {
            const string row = nameof(CheckWiderTwoStoryLadderShortUsesWiderCatwalkYaw);
            AssertFrontLadderYaw(ShipLayoutType.WiderAndTwoStory, 120f, row);
            AssertFrontLadderYaw(ShipLayoutType.TwoStory, 90f, row);
        }

        private static void CheckEachTwoStoryLadderHasAShipExitTriggerAtItsFoot()
        {
            const string row = nameof(CheckEachTwoStoryLadderHasAShipExitTriggerAtItsFoot);
            var failures = new List<string>();
            foreach (ShipLayoutType layout in TwoStoryLayouts)
            {
                foreach ((string ladderPath, string exitPath) in LadderExits)
                {
                    TwoStoryLadderPose ladder = FindLadder(layout, ladderPath, row);
                    TwoStoryTriggerPose exit = FindTrigger(layout, exitPath, row);

                    float centreX = exit.PX + ReverbTriggersLocalX;
                    float centreZ = exit.PZ + ReverbTriggersLocalZ;
                    float extentX = Math.Abs(exit.SX) * 0.5f;
                    float extentZ = Math.Abs(exit.SZ) * 0.5f;
                    float gapX = Math.Max(0f, Math.Abs(ladder.PX - centreX) - extentX);
                    float gapZ = Math.Max(0f, Math.Abs(ladder.PZ - centreZ) - extentZ);
                    float gap = (float)Math.Sqrt(gapX * gapX + gapZ * gapZ);
                    string box = $"x[{centreX - extentX:F3}, {centreX + extentX:F3}] z[{centreZ - extentZ:F3}, {centreZ + extentZ:F3}]";

                    if (!exit.Active)
                        failures.Add($"{layout} ladder {ladderPath}: exit trigger {exitPath} box {box} is inactive");
                    else if (gap > MaxLadderFootGapMeters)
                    {
                        failures.Add(
                            $"{layout} ladder {ladderPath} root (x={ladder.PX:F3}, z={ladder.PZ:F3}): exit trigger {exitPath} box {box} " +
                            $"gap={gap:F3} m (x {gapX:F3}, z {gapZ:F3}) exceeds {MaxLadderFootGapMeters:F1} m");
                    }
                }
            }

            if (failures.Count > 0)
                throw new InvalidOperationException($"{row}: {string.Join("; ", failures)}.");
        }

        private static HashSet<string> PathSet(ShipLayoutType layout, string row)
        {
            IReadOnlyList<TwoStoryTriggerPose> rows = TwoStoryRoomTriggers.For(layout);
            if (rows.Count == 0)
                throw new InvalidOperationException($"{row}: {layout} sets no room triggers.");

            var paths = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < rows.Count; i++)
            {
                TwoStoryTriggerPose pose = rows[i];
                if (!paths.Add(pose.Path))
                    throw new InvalidOperationException($"{row}: {layout} sets {pose.Path} more than once.");

                if (!float.IsFinite(pose.PX) || !float.IsFinite(pose.PY) || !float.IsFinite(pose.PZ) ||
                    !float.IsFinite(pose.SX) || !float.IsFinite(pose.SY) || !float.IsFinite(pose.SZ))
                {
                    throw new InvalidOperationException(
                        $"{row}: {layout} {pose.Path} has a non-finite pose P=({pose.PX}, {pose.PY}, {pose.PZ}) S=({pose.SX}, {pose.SY}, {pose.SZ}).");
                }
            }

            return paths;
        }

        private static void AssertNoRows(ShipLayoutType layout, string row)
        {
            int count = TwoStoryRoomTriggers.For(layout).Count;
            if (count != 0)
                throw new InvalidOperationException($"{row}: {layout} is not a two-story layout but sets {count} room triggers.");
        }

        private static void AssertFrontLadderYaw(ShipLayoutType layout, float expected, string row)
        {
            TwoStoryLadderPose ladder = FindLadder(layout, TwoStoryRoomTriggers.FrontLadderPath, row);
            if (!ladder.SetsYaw || ladder.Yaw != expected)
            {
                string actual = ladder.SetsYaw ? ladder.Yaw.ToString("F1") : "unset (scene yaw kept)";
                throw new InvalidOperationException(
                    $"{row}: {layout} {TwoStoryRoomTriggers.FrontLadderPath} yaw expected {expected:F1}, actual {actual}.");
            }
        }

        private static TwoStoryLadderPose FindLadder(ShipLayoutType layout, string path, string row)
        {
            IReadOnlyList<TwoStoryLadderPose> ladders = TwoStoryRoomTriggers.LaddersFor(layout);
            for (int i = 0; i < ladders.Count; i++)
            {
                if (ladders[i].Path == path)
                    return ladders[i];
            }

            throw new InvalidOperationException($"{row}: {layout} has no ladder root pose for {path}.");
        }

        private static TwoStoryTriggerPose FindTrigger(ShipLayoutType layout, string path, string row)
        {
            IReadOnlyList<TwoStoryTriggerPose> rows = TwoStoryRoomTriggers.For(layout);
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Path == path)
                    return rows[i];
            }

            throw new InvalidOperationException($"{row}: {layout} sets no pose for exit trigger {path}.");
        }
    }
}
