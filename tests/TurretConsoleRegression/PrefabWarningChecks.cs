using System;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // The console's network-prefab warning: never for a registered prefab, once per session for a
    // failure, and again after the disconnect reset.
    internal static class PrefabWarningChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("2145-S1-R1", "PrefabWarningNeverForARegisteredPrefab", PrefabWarningNeverForARegisteredPrefab),
            ("2145-S1-R2", "PrefabWarningOnEveryKindOfFailure", PrefabWarningOnEveryKindOfFailure),
            ("2145-S1-R3", "PrefabWarningOncePerSession", PrefabWarningOncePerSession),
            ("2145-S1-R4", "PrefabWarningRearmsAfterSessionReset", PrefabWarningRearmsAfterSessionReset),
        };

        private static void PrefabWarningNeverForARegisteredPrefab()
        {
            var warning = new TurretConsolePrefabWarning();
            for (int i = 0; i < 3; i++)
                Check.That(!warning.ShouldWarn(true, true), "a hashed, listed prefab never warns (check " + i + ")");

            Check.That(warning.ShouldWarn(false, true), "successes do not spend the session's warning");
        }

        private static void PrefabWarningOnEveryKindOfFailure()
        {
            Check.That(new TurretConsolePrefabWarning().ShouldWarn(false, true), "no hash warns");
            Check.That(new TurretConsolePrefabWarning().ShouldWarn(true, false), "missing from the prefab list warns");
            Check.That(new TurretConsolePrefabWarning().ShouldWarn(false, false), "no hash and not listed warns");
        }

        private static void PrefabWarningOncePerSession()
        {
            var warning = new TurretConsolePrefabWarning();
            Check.That(warning.ShouldWarn(true, false), "the first failure warns");
            Check.That(!warning.ShouldWarn(true, false), "the same failure again stays quiet");
            Check.That(!warning.ShouldWarn(false, true), "a different failure in the same session stays quiet");
            Check.That(!warning.ShouldWarn(true, true), "a success stays quiet");
            Check.That(!warning.ShouldWarn(false, false), "a failure after a success stays quiet");
        }

        private static void PrefabWarningRearmsAfterSessionReset()
        {
            var warning = new TurretConsolePrefabWarning();
            Check.That(warning.ShouldWarn(false, false), "the first session's failure warns");
            Check.That(!warning.ShouldWarn(false, false), "the first session warns once");

            warning.Reset();
            Check.That(!warning.ShouldWarn(true, true), "after the reset a success still never warns");
            Check.That(warning.ShouldWarn(false, false), "after the reset a failure warns again");
            Check.That(!warning.ShouldWarn(false, false), "the next session warns once too");

            warning.Reset();
            warning.Reset();
            Check.That(warning.ShouldWarn(true, false), "a repeated reset re-arms it once");
            Check.That(!warning.ShouldWarn(true, false), "and the warning is spent again");
        }
    }
}
