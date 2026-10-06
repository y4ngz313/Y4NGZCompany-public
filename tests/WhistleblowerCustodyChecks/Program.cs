using System;
using System.Collections.Generic;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

namespace WhistleblowerCustodyChecks
{
    /// <summary>
    /// #963 S14 U1. Headless checks for the witness custody decision: which cause takes the
    /// witness out of a Blacksite escort's hands, in which order two causes resolve, and when
    /// an escort may take him again after a break.
    ///
    /// The production surface (WhistleblowerEnemyAI.Blacksite.cs) is Unity and netcode bound, so
    /// this fixture compiles the pure policy file only and drives the decision directly, exactly
    /// the way ShadowRaidLifecycleChecks compiles ShadowRaidRoundRegistry.cs and
    /// BreachContainerFitChecks compiles BreachContainerFitMath.cs. #1293 R2: custody is an
    /// attachment, so the attachment itself (one body writer, the seat, the extraction release)
    /// is pinned natively by `R2 A1b` in tests/BlacksiteLandingCombatChecks/WitnessCaptureChecks.cs.
    ///
    /// H1 and H2 are labelled historical reproductions: they transcribe the rules that stood on
    /// c00dec4 and assert the defect those rules produce. They never assert that the defect is
    /// correct, and they are what the production change removes.
    /// </summary>
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("C1 each cause in isolation breaks custody with its own name", EachCauseBreaksOnItsOwn);
            Run("C2 two causes at once resolve by precedence for every ordered pair", PrecedenceHoldsForEveryOrderedPair);
            Run("C4 a knockdown frees him only while the setting says so", KnockdownObeysItsSetting);
            Run("C5 free, held, broken and the re-take backoff", StageMatrix);
            Run("C6 the shipped defaults are the plan's", DefaultsMatchThePlan);
            Run("C8 a release hands him to his own state: cowering outside, hiding inside, no run", ReleaseIsHisOwnState);
            Run("H1 historical: today's observation filter loses a witness marched outside", HistoricalObservationFilter);
            Run("H2 historical: today's escape entry always spends one of his escapes", HistoricalEscapeCounter);
            Run("C11 the cooperative approach is admitted only when nothing better claims him", ApproachAdmission);
            Run("C12 #1233 S6 replay round 3 17612-18295, #1293 R2: an escort's fight keeps custody; no leash or combat break exists", OnlyRealEventsBreakCustody);

            if (_failed == 0)
            {
                Console.WriteLine($"Whistleblower custody checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Whistleblower custody checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        /// <summary>Every break cause the policy decides, in its declared precedence order.</summary>
        private static readonly BlacksiteCustodyBreak[] Causes =
        {
            BlacksiteCustodyBreak.WitnessDead,
            BlacksiteCustodyBreak.Knockdown,
            BlacksiteCustodyBreak.EscortDead,
            BlacksiteCustodyBreak.EscortStunned,
        };

        /// <summary>
        /// Drives <see cref="BlacksiteCustodyPolicy.Decide"/> with exactly the inputs that
        /// produce the named causes and nothing else, so a cause can never be reached by an
        /// input the test did not set.
        /// </summary>
        private static BlacksiteCustodyBreak DecideWith(
            bool breakOnKnockdown,
            params BlacksiteCustodyBreak[] active)
        {
            bool escortAlive = true;
            bool escortStunned = false;
            bool knockedDown = false;
            bool witnessDead = false;

            foreach (BlacksiteCustodyBreak cause in active)
            {
                switch (cause)
                {
                    case BlacksiteCustodyBreak.WitnessDead:
                        witnessDead = true;
                        break;
                    case BlacksiteCustodyBreak.Knockdown:
                        knockedDown = true;
                        break;
                    case BlacksiteCustodyBreak.EscortDead:
                        escortAlive = false;
                        break;
                    case BlacksiteCustodyBreak.EscortStunned:
                        escortStunned = true;
                        break;
                    default:
                        throw new InvalidOperationException($"Unhandled cause {cause}.");
                }
            }

            return BlacksiteCustodyPolicy.Decide(
                escortAlive,
                escortStunned,
                knockedDown,
                witnessDead,
                breakOnKnockdown);
        }

        /// <summary>C1: nothing wrong keeps him, and each single input names its own break.</summary>
        private static void EachCauseBreaksOnItsOwn()
        {
            Assert(DecideWith(true) == BlacksiteCustodyBreak.None,
                "A healthy escort broke custody anyway.");

            foreach (BlacksiteCustodyBreak cause in Causes)
            {
                BlacksiteCustodyBreak decided = DecideWith(true, cause);
                Assert(decided == cause, $"Cause {cause} alone decided {decided}.");
                Assert(BlacksiteCustodyPolicy.BreakToken(decided).Length > 0,
                    $"Cause {cause} has no diagnostic token.");
            }

            var tokens = new HashSet<string>(StringComparer.Ordinal);
            foreach (BlacksiteCustodyBreak cause in Causes)
                Assert(tokens.Add(BlacksiteCustodyPolicy.BreakToken(cause)),
                    $"Cause {cause} shares its token with another cause.");
            Assert(BlacksiteCustodyPolicy.BreakToken(BlacksiteCustodyBreak.None) == "none",
                "The kept-custody token is not \"none\".");
        }

        /// <summary>
        /// C2: with two causes live at the same tick the release line has to name one of them,
        /// and it is always the earlier of the two in the declared order. Both orderings of every
        /// pair are driven so the answer cannot depend on the order the inputs were set.
        /// </summary>
        private static void PrecedenceHoldsForEveryOrderedPair()
        {
            int pairs = 0;
            foreach (BlacksiteCustodyBreak first in Causes)
            {
                foreach (BlacksiteCustodyBreak second in Causes)
                {
                    if (first == second)
                        continue;

                    BlacksiteCustodyBreak expected = (int)first < (int)second ? first : second;
                    BlacksiteCustodyBreak decided = DecideWith(true, first, second);
                    Assert(decided == expected,
                        $"{first} with {second} decided {decided}, expected {expected}.");
                    pairs++;
                }
            }

            Assert(pairs == Causes.Length * (Causes.Length - 1),
                $"The pair sweep covered {pairs} ordered pairs, expected {Causes.Length * (Causes.Length - 1)}.");
        }

        /// <summary>
        /// C8 (#1158, #1293 R2): what the freed body does. Round 2 of the 2026-09-20 playtest broke
        /// custody on a cleanup while the pair was OUTSIDE and the witness ran - "event=broken
        /// cause=cleanup" (45300) then "flee distance: 5 tiles" (45301) - because the escape run
        /// settles on no player INSIDE the facility within 25 m, true outside on his first step.
        /// Outside every release is a cower, a knockdown included. #1293 R2: inside, custody starts
        /// no run of its own either: every release hands him back to his own hiding state. The
        /// state index and the stopped agent are Unity-bound, so this pins the decision that picks
        /// them.
        /// </summary>
        private static void ReleaseIsHisOwnState()
        {
            // Causes plus the manifest's own Cleanup, which Decide never returns but every caller
            // of the release may pass - it is the cause the round 2 line reported.
            var breaks = new List<BlacksiteCustodyBreak>(Causes) { BlacksiteCustodyBreak.Cleanup };
            foreach (BlacksiteCustodyBreak cause in breaks)
            {
                BlacksiteCustodyRelease inside = BlacksiteCustodyPolicy.Release(cause, insideFacility: true);
                BlacksiteCustodyRelease outside = BlacksiteCustodyPolicy.Release(cause, insideFacility: false);

                if (cause == BlacksiteCustodyBreak.WitnessDead)
                {
                    Assert(inside == BlacksiteCustodyRelease.DeathOwnsBody
                            && outside == BlacksiteCustodyRelease.DeathOwnsBody,
                        $"A dead witness was disposed of as {inside} inside and {outside} outside.");
                    continue;
                }

                Assert(inside == BlacksiteCustodyRelease.Hiding,
                    $"A {cause} release inside the facility decided {inside}, not his own hiding state.");
                Assert(outside == BlacksiteCustodyRelease.Cower,
                    $"A {cause} release outside the facility decided {outside}: that is the 2026-09-20 round 2 flee.");
            }
        }

        /// <summary>C4: the knockdown break is a host setting, and nothing else changes with it.</summary>
        private static void KnockdownObeysItsSetting()
        {
            Assert(DecideWith(true, BlacksiteCustodyBreak.Knockdown) == BlacksiteCustodyBreak.Knockdown,
                "A knockdown did not free him with the setting on.");
            Assert(DecideWith(false, BlacksiteCustodyBreak.Knockdown) == BlacksiteCustodyBreak.None,
                "A knockdown freed him with the setting off.");

            // With the setting off the other causes still read exactly as they did.
            foreach (BlacksiteCustodyBreak cause in Causes)
            {
                if (cause == BlacksiteCustodyBreak.Knockdown)
                    continue;
                Assert(DecideWith(false, cause) == cause,
                    $"Cause {cause} changed when the knockdown setting went off.");
            }

            // A knocked down witness who is also dead is still reported dead, setting or not.
            Assert(DecideWith(false, BlacksiteCustodyBreak.Knockdown, BlacksiteCustodyBreak.WitnessDead)
                == BlacksiteCustodyBreak.WitnessDead,
                "A dead witness was not reported dead while the knockdown setting was off.");
        }

        /// <summary>
        /// C5: the three stages and the one clock between them. A break starts a backoff during
        /// which no escort may take him, and the backoff ends by itself.
        /// </summary>
        private static void StageMatrix()
        {
            const float far = 99f;
            float reach = BlacksiteCustodySettings.CustodyTakeDistance;
            float backoff = BlacksiteCustodySettings.CustodyRetakeBackoffSeconds;

            BlacksiteCustodyStage free = BlacksiteCustodyPolicy.Stage(
                escortAssigned: false, lastBreak: BlacksiteCustodyBreak.None, secondsSinceBreak: 0f);
            Assert(free == BlacksiteCustodyStage.Free,
                $"A witness nobody has ever held is {free}, not Free.");
            Assert(BlacksiteCustodyPolicy.CanBegin(free, witnessAlive: true, escortAlive: true, takeDistanceMetres: reach),
                "An escort within the take distance was refused a free witness.");
            Assert(!BlacksiteCustodyPolicy.CanBegin(free, witnessAlive: true, escortAlive: true, takeDistanceMetres: far),
                "An escort standing well away from the witness was allowed to take him.");
            Assert(!BlacksiteCustodyPolicy.CanBegin(free, witnessAlive: false, escortAlive: true, takeDistanceMetres: reach),
                "A dead witness was taken into custody.");
            Assert(!BlacksiteCustodyPolicy.CanBegin(free, witnessAlive: true, escortAlive: false, takeDistanceMetres: reach),
                "A dead escort took a witness into custody.");

            BlacksiteCustodyStage held = BlacksiteCustodyPolicy.Stage(
                escortAssigned: true, lastBreak: BlacksiteCustodyBreak.None, secondsSinceBreak: 0f);
            Assert(held == BlacksiteCustodyStage.Held, $"A witness with an escort is {held}, not Held.");
            Assert(!BlacksiteCustodyPolicy.CanBegin(held, witnessAlive: true, escortAlive: true, takeDistanceMetres: reach),
                "A second escort took a witness who is already in custody.");

            foreach (BlacksiteCustodyBreak cause in Causes)
            {
                BlacksiteCustodyStage broken = BlacksiteCustodyPolicy.Stage(
                    escortAssigned: false, lastBreak: cause, secondsSinceBreak: 0f);
                Assert(broken == BlacksiteCustodyStage.Broken,
                    $"A custody broken by {cause} is {broken}, not Broken.");
                Assert(!BlacksiteCustodyPolicy.CanBegin(broken, witnessAlive: true, escortAlive: true, takeDistanceMetres: reach),
                    $"An escort re-took the witness in the same tick a {cause} break freed him.");

                BlacksiteCustodyStage stillBroken = BlacksiteCustodyPolicy.Stage(
                    escortAssigned: false, lastBreak: cause, secondsSinceBreak: backoff - 0.01f);
                Assert(stillBroken == BlacksiteCustodyStage.Broken,
                    $"A {cause} break stopped holding one hundredth of a second before the backoff ran out.");

                BlacksiteCustodyStage freeAgain = BlacksiteCustodyPolicy.Stage(
                    escortAssigned: false, lastBreak: cause, secondsSinceBreak: backoff);
                Assert(freeAgain == BlacksiteCustodyStage.Free,
                    $"A {cause} break still held the witness when the backoff ran out.");
                Assert(BlacksiteCustodyPolicy.CanBegin(freeAgain, witnessAlive: true, escortAlive: true, takeDistanceMetres: reach),
                    $"An escort was refused after the {cause} backoff ran out.");
            }

            // A break that happened while an escort is somehow still assigned is still Held: the
            // stage follows the assignment, and the release is what clears it.
            BlacksiteCustodyStage heldDespiteBreak = BlacksiteCustodyPolicy.Stage(
                escortAssigned: true, lastBreak: BlacksiteCustodyBreak.EscortStunned, secondsSinceBreak: 0f);
            Assert(heldDespiteBreak == BlacksiteCustodyStage.Held,
                "An assigned escort did not keep the witness Held.");
        }

        /// <summary>C6: the values the plan fixed for this unit.</summary>
        private static void DefaultsMatchThePlan()
        {
            Assert(BlacksiteCustodySettings.EscortEnabled, "The escort master switch does not default on.");
            Assert(BlacksiteCustodySettings.CustodyBrokenByKnockdown, "Custody Broken By Knockdown does not default on.");
            AssertNear(BlacksiteCustodySettings.CustodyTakeDistance, 1.2f, "CustodyTakeDistance");
            AssertNear(BlacksiteCustodySettings.CustodyRetakeBackoffSeconds, 15f, "CustodyRetakeBackoffSeconds");
        }

        /// <summary>
        /// C11, #874 F02. The recognition's admission. Every term refuses on its own, and the
        /// cooldown is the SAME stage machine the take reads, so a rescue cannot be undone from
        /// either end.
        /// </summary>
        private static void ApproachAdmission()
        {
            BlacksiteCustodyStage free = BlacksiteCustodyPolicy.Stage(
                escortAssigned: false, lastBreak: BlacksiteCustodyBreak.None, secondsSinceBreak: 0f);
            Assert(BlacksiteCustodyPolicy.CanApproachEscort(free, true, true, false),
                "A free witness on his feet with nobody near him would not walk to a soldier.");
            Assert(!BlacksiteCustodyPolicy.CanApproachEscort(free, false, true, false),
                "A witness walked to a soldier with the escort setting switched off.");
            Assert(!BlacksiteCustodyPolicy.CanApproachEscort(free, true, false, false),
                "A witness who cannot walk - dead, neutralized, on the floor - still set off.");
            Assert(!BlacksiteCustodyPolicy.CanApproachEscort(free, true, true, true),
                "A crew member at arm's length did not outrank the squad.");

            Assert(!BlacksiteCustodyPolicy.CanApproachEscort(
                    BlacksiteCustodyPolicy.Stage(escortAssigned: true,
                        lastBreak: BlacksiteCustodyBreak.None, secondsSinceBreak: 0f), true, true, false),
                "A witness already in an escort's hands went looking for another one.");

            float backoff = BlacksiteCustodySettings.CustodyRetakeBackoffSeconds;
            foreach (BlacksiteCustodyBreak cause in Causes)
            {
                Assert(!BlacksiteCustodyPolicy.CanApproachEscort(
                        BlacksiteCustodyPolicy.Stage(false, cause, backoff - 0.01f), true, true, false),
                    $"A witness freed by {cause} walked straight back inside the re-take backoff, "
                    + "which undoes the rescue the crew earned.");
                Assert(BlacksiteCustodyPolicy.CanApproachEscort(
                        BlacksiteCustodyPolicy.Stage(false, cause, backoff), true, true, false),
                    $"A witness freed by {cause} never rejoined the squad even after the backoff ran out.");
            }
        }

        /// <summary>
        /// H1, historical reproduction of c00dec4. WhistleblowerEnemyAI.PlayerObserves filtered
        /// every candidate through IsLivingInteriorPlayer, which required player.isInsideFactory
        /// unconditionally. Once the squad marched the witness out of the facility no player could
        /// observe him, so IsObservedRecently went false and the contract card flipped from
        /// "Neutralize the witness" back to "Locate the witness" at the exact moment the crew could
        /// see him being walked to the dropship. This asserts the defect; #963 S14 U1 replaces the
        /// filter on the observation path with the same-world test modelled beside it.
        /// </summary>
        private static void HistoricalObservationFilter()
        {
            // The rule as it stood: the player must be inside the factory, whatever world the
            // witness is in.
            Func<bool, bool, bool> legacy = (playerInside, witnessInside) => playerInside;
            // The rule this unit ships: both bodies must be in the same world.
            Func<bool, bool, bool> sameWorld = (playerInside, witnessInside) => playerInside == witnessInside;

            Assert(!legacy(false, false),
                "H1 no longer reproduces: the old filter accepted a player standing outside.");
            Assert(sameWorld(false, false),
                "The same-world rule refuses a player standing next to the witness outside.");
            Assert(legacy(true, true) == sameWorld(true, true),
                "The same-world rule changed the answer for the interior case the mod has always had.");
            Assert(legacy(true, false) && !sameWorld(true, false),
                "The same-world rule did not stop an interior player observing a witness who is outside.");
        }

        /// <summary>
        /// H2, historical reproduction of c00dec4. WhistleblowerEnemyAI.BeginEscapeServer is the
        /// only entry into EscapeState, and it increments _escapesCompleted and notifies the
        /// contract on every entry. A custody break routed through it would therefore spend one of
        /// his four escapes each time a shovel freed him, and four rescues would drop him into his
        /// permanent last stand. This asserts the defect; a custody break spends nothing (#1293 R2:
        /// it starts no run at all and hands him to his own state, C8).
        /// </summary>
        private static void HistoricalEscapeCounter()
        {
            const int maxEscapes = 4;
            int escapes = 0;

            // Transcription of the only escape entry that existed: guard, then increment.
            Func<bool> legacyBeginEscape = () =>
            {
                if (escapes >= maxEscapes)
                    return false;
                escapes++;
                return true;
            };

            for (int i = 0; i < maxEscapes; i++)
                Assert(legacyBeginEscape(), $"The old escape entry refused escape {i + 1}.");

            Assert(escapes == maxEscapes,
                $"H2 no longer reproduces: four custody breaks spent {escapes} escapes, expected {maxEscapes}.");
            Assert(!legacyBeginEscape(),
                "H2 no longer reproduces: a fifth escape was allowed, so the last stand was never reached.");
        }

        /// <summary>
        /// C12, #1233 S6 then #1293 R2, replaying round 3 of the 2026-09-27 run. The witness had
        /// been held for 31.8 s, inside, when member 1's exact visual of a camouflaged Dreadweaver
        /// at 6.8 m (line 17612) armed the escort's cargo latch and broke custody as escortCombat
        /// (line 18280, t=1158.72). S6 narrowed the latch; #1293 R2 removes the break: the witness
        /// is attached to his escort, a carrier in combat keeps his hold, and the gap between the
        /// two bodies is not a measurement any more. So the tick at 1158.72 keeps him whatever the
        /// latch says, and neither a leash nor an escortCombat cause can be produced: no break
        /// cause carries either token. This row is the policy half only; the carrier's own drop
        /// paths (the threat tick and a direct hit) are proved on a real soldier by the native
        /// HitContract row (i) escortHit/reachable in tests/BlacksiteLandingCombatChecks.
        /// </summary>
        private static void OnlyRealEventsBreakCustody()
        {
            const float logSinceTaken = 31.8f;
            Assert(BlacksiteCustodyPolicy.Stage(escortAssigned: true, BlacksiteCustodyBreak.None, logSinceTaken) == BlacksiteCustodyStage.Held,
                "At 1126-1158 the witness is Held: an assigned escort is the whole of that stage.");
            Assert(DecideWith(true) == BlacksiteCustodyBreak.None,
                "t=1158.72: an escort answering a threat is alive and on his feet, so custody must stay intact.");

            foreach (BlacksiteCustodyBreak cause in (BlacksiteCustodyBreak[])Enum.GetValues(typeof(BlacksiteCustodyBreak)))
            {
                string token = BlacksiteCustodyPolicy.BreakToken(cause);
                Assert(token != "leash" && token != "escortCombat",
                    $"Break cause {cause} still prints cause={token}: custody ends only on a real event.");
            }
        }

        private static void Run(string name, Action check)
        {
            try
            {
                check();
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception e)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}: {e.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static void AssertNear(float actual, float expected, string name)
        {
            if (Math.Abs(actual - expected) > 0.0001f)
                throw new InvalidOperationException($"{name} is {actual}, expected {expected}.");
        }
    }
}
