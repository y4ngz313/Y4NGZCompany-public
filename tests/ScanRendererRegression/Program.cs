using System;
using Y4NGZCompany.Experience.UITheme;

namespace ScanRendererRegression
{
    /// <summary>
    /// #1523 S3: off-engine proof of the Y4NGZUI Scan renderer. Links the real engine-light controller,
    /// view model and label style plus the Core seams they read (surface ownership, theme state, the
    /// suppression registry, the label-override seam) and drives them through Unity stubs and a fake
    /// overlay. See README.md; the rows are S1 to S8 in <see cref="ScanRows"/> and the #1523 (H2) cue
    /// edges H2-S1 to H2-S4 in <see cref="HairlineScanRows"/>; the #1523 (S10) Scan prefab reader rows G2-S1 to G2-S5
    /// are in <see cref="PrefabScanRows"/>; the #1523 (K1) sweep reveal, tally and distance rows K1-S1 to K1-S6,
    /// K1-T1 to K1-T3, K1-D1 and K1-O1 are in <see cref="SweepScanRows"/>; the #1523 (K2) threat tag and hold-to-pin
    /// rows K2-S1 to K2-S12 and K2-O1 are in <see cref="ThreatPinScanRows"/>; the scan under the Immersive frame, VS-O1,
    /// VS-Y1, VS-Y2, VS-P1 and VS-P2, is in <see cref="VisorScanViewRows"/>; the #2066 (S3) node box, merge, text and
    /// bounds rows G2-S6 to G2-S13 are in <see cref="BoxScanRows"/>.
    /// </summary>
    internal static class Program
    {
        private static int _passes;
        private static int _failures;

        private static int Main()
        {
            // #1523 V1: Hairline is effective only while its package is registered.
            HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline, "Hairline"));
            try
            {
                ScanRows.Run();
                ConcealerRows.Run();
                HairlineScanRows.Run();
                PrefabScanRows.Run();
                SweepScanRows.Run();
                ThreatPinScanRows.Run();
                VisorScanViewRows.Run();
                VisorScanOwnerRows.Run();
                VisorScanFlashRows.Run();
                BoxScanRows.Run();
            }
            finally
            {
                Scenario.ResetCoreState();
            }

            Console.WriteLine(_failures == 0
                ? $"ScanRendererRegression: all {_passes} checks passed."
                : $"ScanRendererRegression: FAILED {_failures} check(s), {_passes} passed.");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>Records one check; the message names its row id and is printed on failure.</summary>
        internal static void That(bool condition, string message)
        {
            if (condition)
            {
                _passes++;
                return;
            }

            _failures++;
            Console.Error.WriteLine("FAIL " + message);
        }

        /// <summary>Runs a row; an exception is a failure of that row, not a crash of the suite.</summary>
        internal static void Row(string id, Action row)
        {
            try
            {
                row();
            }
            catch (Exception ex)
            {
                _failures++;
                Console.Error.WriteLine($"FAIL {id}: the row threw {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
