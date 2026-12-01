using System;
using Y4NGZCompany.RoundSetup;
using static Checks;

namespace Y4NGZCompany.Tests.RoundSetupRegression
{
    internal static class Program
    {
        private static int Main()
        {
            try
            {
                OneShotUsedClears();
                OneShotUnusedClearsOnShipLeft();
                OneShotSetAfterLandingWaitsForNext();
                StickySurvivesLandings();
                TryUseBeforeLandingKeepsValue();
                ClearEmptiesBoundValues();
                SetReplacesAndUnbinds();
                ContractForceChecks.Run(Assert);
                EscalationForceChecks.Run(Assert);
                RuntimeEscalationDrawChecks.Run(Assert);

                Console.WriteLine("Round setup regression tests passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }

        private static void OneShotUsedClears()
        {
            const string id = "[1950-P10a-F1 OneShotUsedClears]";
            var slot = new RoundSetupForce<int>();
            slot.Set(7, sticky: false);
            slot.NoteLandingStarted();
            Assert(slot.TryUse(out int value) && value == 7, id + " the bound one-shot was not returned.");
            Assert(!slot.IsSet, id + " the one-shot stayed set after it was used.");
        }

        private static void OneShotUnusedClearsOnShipLeft()
        {
            const string id = "[1950-P10a-F2 OneShotUnusedClearsOnShipLeft]";
            var slot = new RoundSetupForce<int>();
            slot.Set(7, sticky: false);
            slot.NoteLandingStarted();
            slot.NoteShipLeft();
            Assert(!slot.IsSet, id + " an unused bound one-shot survived the ship leaving.");
            Assert(!slot.TryUse(out _), id + " a cleared one-shot was still usable.");
        }

        private static void OneShotSetAfterLandingWaitsForNext()
        {
            const string id = "[1950-P10a-F3 OneShotSetAfterLandingWaitsForNext]";
            var slot = new RoundSetupForce<int>();
            slot.NoteLandingStarted();
            slot.Set(7, sticky: false);
            Assert(!slot.TryUse(out _), id + " a value set after the landing started was used this landing.");
            slot.NoteShipLeft();
            Assert(slot.IsSet && slot.Value == 7, id + " the unbound one-shot was cleared by the ship leaving.");
            slot.NoteLandingStarted();
            Assert(slot.TryUse(out int value) && value == 7, id + " the next landing did not get the value.");
        }

        private static void StickySurvivesLandings()
        {
            const string id = "[1950-P10a-F4 StickySurvivesLandings]";
            var slot = new RoundSetupForce<int>();
            slot.Set(3, sticky: true);
            for (int landing = 0; landing < 2; landing++)
            {
                slot.NoteLandingStarted();
                Assert(slot.TryUse(out int value) && value == 3, id + " the sticky value was not used on landing " + landing + ".");
                slot.NoteShipLeft();
                Assert(!slot.BoundToLanding && !slot.TryUse(out _),
                    id + " the sticky value stayed bound after the ship left landing " + landing + ".");
            }

            Assert(slot.IsSet && slot.Sticky && slot.Value == 3, id + " the sticky value did not stay set.");
        }

        private static void TryUseBeforeLandingKeepsValue()
        {
            const string id = "[1950-P10a-F5 TryUseBeforeLandingKeepsValue]";
            var slot = new RoundSetupForce<int>();
            slot.Set(5, sticky: false);
            Assert(!slot.TryUse(out _), id + " a value was used before any landing started.");
            Assert(slot.IsSet && slot.Value == 5 && !slot.BoundToLanding, id + " the value changed before any landing started.");
        }

        private static void ClearEmptiesBoundValues()
        {
            const string id = "[1950-P10a-F6 ClearEmptiesBoundValues]";
            foreach (bool sticky in new[] { true, false })
            {
                var slot = new RoundSetupForce<string>();
                slot.Set("x", sticky);
                slot.NoteLandingStarted();
                slot.Clear();
                Assert(!slot.IsSet && slot.Value == null && !slot.Sticky && !slot.BoundToLanding,
                    id + " Clear left state behind (sticky=" + sticky + ").");
                Assert(!slot.TryUse(out _), id + " a cleared slot was still usable (sticky=" + sticky + ").");
            }
        }

        private static void SetReplacesAndUnbinds()
        {
            const string id = "[1950-P10a-F7 SetReplacesAndUnbinds]";
            var slot = new RoundSetupForce<int>();
            slot.Set(1, sticky: true);
            slot.NoteLandingStarted();
            slot.Set(2, sticky: false);
            Assert(slot.IsSet && slot.Value == 2 && !slot.Sticky, id + " Set did not replace value and stickiness.");
            Assert(!slot.BoundToLanding && !slot.TryUse(out _), id + " Set did not unbind the value.");
        }
    }
}
