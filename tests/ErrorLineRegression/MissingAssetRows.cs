using BepInEx.Logging;
using Y4NGZCompany.Facility.Interior;
using Y4NGZCore.Diagnostics;
using static TestRun;

namespace ErrorLineRegression
{
    // LethalCCTV's fixture assets: a bundle that is present but does not hold an asset the mod looks up,
    // and no fixture bundle that opens at all.
    internal static class MissingAssetRows
    {
        private const string Bundle = "lethalcctv-fixtures-test";
        private const string AssetType = "AnimationClip";
        private const string Asset = "Fixture_Rotor_Idle_Test";

        internal static void Run()
        {
            MissWarnsOncePerSessionNamingAssetTypeAndBundle();
            UnopenedBundleErrorsOncePerSessionNamingTheBundle();
        }

        private static void MissWarnsOncePerSessionNamingAssetTypeAndBundle()
        {
            LogGate.ResetForTests();
            var recorder = new LogRecorder();

            CctvFixtureAssetMisses.Report(recorder.Log, Bundle, AssetType, Asset, 12);
            string line = recorder.Lines.Count == 1 && recorder.Lines[0].Level == LogLevel.Warning ? recorder.Lines[0].Text : null;
            Assert(line != null, "fixture asset miss: one Warning; was " + Describe(recorder));
            Assert(line != null && line.Contains(Asset) && line.Contains(AssetType) && line.Contains(Bundle),
                "fixture asset miss: the line names the asset, its type and the bundle; was " + line);

            CctvFixtureAssetMisses.Report(recorder.Log, Bundle, AssetType, Asset, 12);
            Assert(recorder.Lines.Count == 1, "fixture asset miss: the same miss again writes nothing; was " + Describe(recorder));

            LogGate.ClearRound();
            CctvFixtureAssetMisses.Report(recorder.Log, Bundle, AssetType, Asset, 12);
            Assert(recorder.Lines.Count == 1, "fixture asset miss: a new round does not re-arm it (once per session)");

            CctvFixtureAssetMisses.Report(recorder.Log, Bundle, AssetType, "Fixture_Other_Test", 12);
            Assert(recorder.Count(LogLevel.Warning) == 2 && recorder.Lines[1].Text.Contains("Fixture_Other_Test"),
                "fixture asset miss: a different asset gets its own Warning; was " + Describe(recorder));

            CctvFixtureAssetMisses.Report(recorder.Log, "lethalcctv-camera-test", AssetType, Asset, 3);
            Assert(recorder.Count(LogLevel.Warning) == 3 && recorder.Lines[2].Text.Contains("lethalcctv-camera-test"),
                "fixture asset miss: the same asset in another bundle gets its own Warning; was " + Describe(recorder));

            LogGate.ResetForTests();
            CctvFixtureAssetMisses.Report(recorder.Log, Bundle, AssetType, Asset, 12);
            Assert(recorder.Count(LogLevel.Warning) == 4, "fixture asset miss: a new session writes it again");

            LogGate.ResetForTests();
        }

        private static void UnopenedBundleErrorsOncePerSessionNamingTheBundle()
        {
            const string OwnBundle = "lethalcctv-fixtures.bundle";
            const string ContractsBundle = "lgucontracts.bundle";
            LogGate.ResetForTests();
            var recorder = new LogRecorder();

            CctvFixtureAssetMisses.ReportBundleUnavailable(recorder.Log, OwnBundle, ContractsBundle);
            string line = recorder.Lines.Count == 1 && recorder.Lines[0].Level == LogLevel.Error ? recorder.Lines[0].Text : null;
            Assert(line != null, "unopened fixture bundle: one Error; was " + Describe(recorder));
            Assert(line != null && line.Contains(OwnBundle), "unopened fixture bundle: the line names the bundle file; was " + line);

            CctvFixtureAssetMisses.ReportBundleUnavailable(recorder.Log, OwnBundle, ContractsBundle);
            LogGate.ClearRound();
            CctvFixtureAssetMisses.ReportBundleUnavailable(recorder.Log, OwnBundle, ContractsBundle);
            Assert(recorder.Count(LogLevel.Error) + recorder.Count(LogLevel.Warning) == 1,
                "unopened fixture bundle: a second call and a new round add nothing (once per session); was " + Describe(recorder));

            LogGate.ResetForTests();
        }

        private static string Describe(LogRecorder recorder)
            => recorder.Lines.Count + " line(s): " + string.Join(" | ", recorder.Lines.ConvertAll(l => l.Level + " " + l.Text));
    }
}
