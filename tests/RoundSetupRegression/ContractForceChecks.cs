using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.RoundSetup;

namespace Y4NGZCompany.Tests.RoundSetupRegression
{
    /// <summary>The contract debug force over the rolled table, the route locks and the landing slot.</summary>
    internal static class ContractForceChecks
    {
        private static readonly MoonContractType[] Selectable =
        {
            MoonContractType.None,
            MoonContractType.Whistleblower,
            MoonContractType.BlackoutAudit,
            MoonContractType.ShadowRaid,
            MoonContractType.Survey,
            MoonContractType.LguDataRetrieval
        };

        // Three levels whose ids match their list index.
        private static readonly int[] LevelIds = { 0, 1, 2 };

        internal static void Run(Action<bool, string> assert)
        {
            ForcedBeatsRolledPick(assert);
            OrbitReplacesLock(assert);
            LandedRoundKeepsItsContract(assert);
            ClearRestoresRolledPick(assert);
            OneShotThroughPrime(assert);
            StickyThroughTwoLandings(assert);
            LevelIdDuplicateFollowsForce(assert);
            CannotWorkRefusals(assert);
            UndefinedOrRetiredIdRefused(assert);
            UsedOneShotRestoredAtLobbyEnd(assert);
        }

        private static Dictionary<int, MoonContractType> Rolled(params MoonContractType[] picks)
        {
            var table = new Dictionary<int, MoonContractType>();
            for (int i = 0; i < picks.Length; i++)
                table[i] = picks[i];
            return table;
        }

        private static Dictionary<int, RoundSetupForce<MoonContractType>> Forced(int index, MoonContractType contract, bool sticky)
        {
            var slot = new RoundSetupForce<MoonContractType>();
            slot.Set(contract, sticky);
            return new Dictionary<int, RoundSetupForce<MoonContractType>> { [index] = slot };
        }

        private static void ForcedBeatsRolledPick(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C1 ForcedBeatsRolledPick]";
            var assignments = Rolled(MoonContractType.Survey, MoonContractType.None, MoonContractType.Survey);
            var locks = new Dictionary<int, MoonContractType>();
            MoonContractForceRule.Overlay(assignments, locks, Forced(1, MoonContractType.Whistleblower, false), LevelIds, inOrbit: true, landedIndex: -1);
            assert(assignments[1] == MoonContractType.Whistleblower, id + " a forced value lost to a rolled None.");
            assert(assignments[0] == MoonContractType.Survey && assignments[2] == MoonContractType.Survey,
                id + " the force changed a moon it was not set on.");
            assert(locks.Count == 0, id + " the overlay invented a route lock.");

            MoonContractForceRule.Overlay(assignments, locks, Forced(0, MoonContractType.None, false), LevelIds, inOrbit: true, landedIndex: -1);
            assert(assignments[0] == MoonContractType.None, id + " a forced None lost to a rolled contract.");
        }

        private static void OrbitReplacesLock(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C2 OrbitReplacesLock]";
            var assignments = Rolled(MoonContractType.Survey, MoonContractType.Survey, MoonContractType.None);
            var locks = new Dictionary<int, MoonContractType> { [1] = MoonContractType.Survey };
            MoonContractForceRule.Overlay(assignments, locks, Forced(1, MoonContractType.ShadowRaid, false), LevelIds, inOrbit: true, landedIndex: -1);
            assert(locks[1] == MoonContractType.ShadowRaid, id + " in orbit the force did not replace the route lock.");
            assert(assignments[1] == MoonContractType.ShadowRaid, id + " the table and the lock disagree after the force.");
        }

        private static void LandedRoundKeepsItsContract(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C3 LandedRoundKeepsItsContract]";
            var assignments = Rolled(MoonContractType.Survey, MoonContractType.Survey, MoonContractType.None);
            var locks = new Dictionary<int, MoonContractType> { [1] = MoonContractType.Survey };
            var forced = Forced(1, MoonContractType.ShadowRaid, true);
            MoonContractForceRule.Overlay(assignments, locks, forced, LevelIds, inOrbit: false, landedIndex: 1);
            assert(locks[1] == MoonContractType.Survey && assignments[1] == MoonContractType.Survey,
                id + " a landed round lost its locked contract to the force.");

            var unlockedLanded = Rolled(MoonContractType.Survey, MoonContractType.None, MoonContractType.None);
            MoonContractForceRule.Overlay(unlockedLanded, new Dictionary<int, MoonContractType>(), forced, LevelIds, inOrbit: false, landedIndex: 1);
            assert(unlockedLanded[1] == MoonContractType.None, id + " the landed moon's entry changed mid-round without a lock.");

            // The next orbit clears the locks and re-rolls; the overlay then shows the force.
            var nextRoll = Rolled(MoonContractType.Survey, MoonContractType.Survey, MoonContractType.None);
            var nextLocks = new Dictionary<int, MoonContractType>();
            MoonContractForceRule.Overlay(nextRoll, nextLocks, forced, LevelIds, inOrbit: true, landedIndex: -1);
            assert(nextRoll[1] == MoonContractType.ShadowRaid, id + " the force did not reach the next landing's assignment.");
        }

        private static void ClearRestoresRolledPick(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C4 ClearRestoresRolledPick]";
            var assignments = Rolled(MoonContractType.Survey, MoonContractType.Survey, MoonContractType.None);
            var locks = new Dictionary<int, MoonContractType> { [1] = MoonContractType.Survey };
            MoonContractForceRule.Overlay(assignments, locks, Forced(1, MoonContractType.Whistleblower, false), LevelIds, inOrbit: true, landedIndex: -1);
            bool changed = MoonContractForceRule.SetPick(assignments, locks, LevelIds, 1, MoonContractType.Survey, inOrbit: true, landedIndex: -1);
            assert(changed && assignments[1] == MoonContractType.Survey, id + " clearing did not restore the rolled contract.");
            assert(locks[1] == MoonContractType.Survey, id + " clearing in orbit did not restore the route lock.");

            var landedLocks = new Dictionary<int, MoonContractType> { [1] = MoonContractType.Whistleblower };
            var landed = Rolled(MoonContractType.Survey, MoonContractType.Whistleblower, MoonContractType.None);
            assert(!MoonContractForceRule.SetPick(landed, landedLocks, LevelIds, 1, MoonContractType.Survey, inOrbit: false, landedIndex: 1)
                   && landedLocks[1] == MoonContractType.Whistleblower,
                id + " clearing mid-round changed the running round's contract.");
        }

        private static void OneShotThroughPrime(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C5 OneShotThroughPrime]";
            var forced = Forced(1, MoonContractType.Whistleblower, false);
            var assignments = Rolled(MoonContractType.Survey, MoonContractType.None, MoonContractType.None);
            var locks = new Dictionary<int, MoonContractType> { [1] = MoonContractType.None };
            MoonContractForceRule.Overlay(assignments, locks, forced, LevelIds, inOrbit: true, landedIndex: -1);

            RoundSetupForce<MoonContractType> slot = forced[1];
            slot.NoteLandingStarted();
            assert(slot.TryUse(out MoonContractType used) && used == MoonContractType.Whistleblower,
                id + " the landing did not use the forced contract.");
            assert(locks[1] == MoonContractType.Whistleblower, id + " the primed round's lock does not hold the forced contract.");
            assert(!slot.IsSet, id + " the one-shot survived its landing.");

            // The used slot is still in the map and its value reset to None: the next orbit's
            // overlay must skip it and keep the rolled Survey.
            var nextRoll = Rolled(MoonContractType.None, MoonContractType.Survey, MoonContractType.None);
            MoonContractForceRule.Overlay(nextRoll, new Dictionary<int, MoonContractType>(), forced, LevelIds, inOrbit: true, landedIndex: -1);
            assert(nextRoll[1] == MoonContractType.Survey, id + " a used one-shot still overwrote the next orbit's roll.");
        }

        private static void StickyThroughTwoLandings(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C6 StickyThroughTwoLandings]";
            var forced = Forced(2, MoonContractType.Survey, true);
            RoundSetupForce<MoonContractType> slot = forced[2];
            for (int landing = 1; landing <= 2; landing++)
            {
                var roll = Rolled(MoonContractType.None, MoonContractType.None, MoonContractType.None);
                var locks = new Dictionary<int, MoonContractType>();
                MoonContractForceRule.Overlay(roll, locks, forced, LevelIds, inOrbit: true, landedIndex: -1);
                assert(roll[2] == MoonContractType.Survey, id + $" landing {landing}'s orbit did not show the sticky force.");
                slot.NoteLandingStarted();
                assert(slot.TryUse(out MoonContractType used) && used == MoonContractType.Survey,
                    id + $" landing {landing} did not use the sticky force.");
                slot.NoteShipLeft();
                assert(slot.IsSet, id + $" the sticky force ended after landing {landing}.");
            }
        }

        private static void LevelIdDuplicateFollowsForce(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C7 LevelIdDuplicateFollowsForce]";
            // The roll mirrors index 2 under its level id 7, which no list index holds.
            int[] levelIds = { 0, 1, 7 };
            var assignments = new Dictionary<int, MoonContractType>
            {
                [0] = MoonContractType.None,
                [1] = MoonContractType.None,
                [2] = MoonContractType.None,
                [7] = MoonContractType.None
            };
            MoonContractForceRule.Overlay(assignments, new Dictionary<int, MoonContractType>(), Forced(2, MoonContractType.Survey, false),
                levelIds, inOrbit: true, landedIndex: -1);
            assert(assignments[2] == MoonContractType.Survey && assignments[7] == MoonContractType.Survey,
                id + " the level id key the roll fills disagrees with the forced index key.");

            // Level id 0 belongs to the level at index 0, so a force on index 2 must not write it.
            int[] taken = { 0, 1, 0 };
            assert(MoonContractForceRule.DuplicateKey(taken, 2) == -1, id + " a force wrote another level's index key.");
            assert(MoonContractForceRule.DuplicateKey(new[] { 5, 5, MoonContractForceRule.NoLevel }, 1) == -1,
                id + " a second level with the same id took the key the first one owns.");
        }

        private static void CannotWorkRefusals(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C8 CannotWorkRefusals]";
            assert(MoonContractForceRule.Refusal(MoonContractType.LguDataRetrieval, "Data Retrieval", "41 Experimentation",
                    capabilityAvailable: false, noContractMoon: false, interiorPoolFailure: null) != null,
                id + " an LGU contract was accepted without Lategame Upgrades.");
            assert(MoonContractForceRule.Refusal(MoonContractType.Survey, "Survey", "71 Gordion",
                    capabilityAvailable: true, noContractMoon: true, interiorPoolFailure: null) != null,
                id + " a contract was accepted on a no-contract moon.");
            string pool = MoonContractForceRule.Refusal(MoonContractType.ShadowRaid, "Shadow Raid", "41 Experimentation",
                capabilityAvailable: true, noContractMoon: false, interiorPoolFailure: "no authored Shadow Raid placement flows are configured");
            assert(pool != null && pool.Contains("no authored Shadow Raid placement flows are configured", StringComparison.Ordinal),
                id + " an empty interior pool was accepted or its reason was not quoted.");
            assert(MoonContractForceRule.Refusal(MoonContractType.BlackoutAudit, "Blackout Audit", "41 Experimentation",
                    capabilityAvailable: true, noContractMoon: false, interiorPoolFailure: "no blackout-approved dungeon flows were found") != null,
                id + " Blackout Audit was accepted with no approved interior.");
            assert(MoonContractForceRule.Refusal(MoonContractType.Whistleblower, "Whistleblower", "41 Experimentation",
                    capabilityAvailable: true, noContractMoon: false, interiorPoolFailure: "unused") == null,
                id + " a contract with no interior pool was refused for one.");
            assert(MoonContractForceRule.Refusal(MoonContractType.None, "Salvage", "71 Gordion",
                    capabilityAvailable: true, noContractMoon: true, interiorPoolFailure: null) == null,
                id + " None was refused on a no-contract moon.");
            assert(MoonContractForceRule.Refusal(MoonContractType.Survey, "Survey", "41 Experimentation",
                    capabilityAvailable: true, noContractMoon: false, interiorPoolFailure: null) == null,
                id + " a contract that works was refused.");
        }

        private static void UndefinedOrRetiredIdRefused(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C9 UndefinedOrRetiredIdRefused]";
            foreach (string text in new[] { "2", "8", "11", "99", "-1", "4", "Defuse", "" })
                assert(!MoonContractForceRule.TryParseContract(text, Selectable, out _, out string reason) && reason != null,
                    id + $" '{text}' parsed as a contract.");
            assert(!MoonContractForceRule.TryParseContract("Payload", Selectable, out _, out _),
                id + " a contract outside the selectable list parsed.");
            assert(MoonContractForceRule.TryParseContract(" shadowraid ", Selectable, out MoonContractType parsed, out _)
                   && parsed == MoonContractType.ShadowRaid,
                id + " an enum name in another case did not parse.");
        }

        private static void UsedOneShotRestoredAtLobbyEnd(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-C10 UsedOneShotRestoredAtLobbyEnd]";
            const MoonContractType rolled = MoonContractType.Survey;

            // The orbit routed to index 2, then to index 1 (both locked Survey), and one-shots replaced
            // both. The landing on index 1 used its one-shot; the ship leaving dropped index 2's unused
            // one. The store holds neither while the table and the locks keep both forced values.
            var forced = Forced(1, MoonContractType.Whistleblower, false);
            var routedElsewhere = new RoundSetupForce<MoonContractType>();
            routedElsewhere.Set(MoonContractType.ShadowRaid, sticky: false);
            forced[2] = routedElsewhere;
            var assignments = Rolled(MoonContractType.None, rolled, rolled);
            var locks = new Dictionary<int, MoonContractType> { [1] = rolled, [2] = rolled };
            MoonContractForceRule.Overlay(assignments, locks, forced, LevelIds, inOrbit: true, landedIndex: -1);
            forced[1].NoteLandingStarted();
            routedElsewhere.NoteLandingStarted();
            assert(forced[1].TryUse(out _) && !forced[1].IsSet, id + " the landing did not use the one-shot.");
            routedElsewhere.NoteShipLeft();
            assert(!routedElsewhere.IsSet, id + " the unused one-shot on the other routed moon survived the ship leaving.");
            assert(assignments[1] == MoonContractType.Whistleblower && locks[1] == MoonContractType.Whistleblower
                   && assignments[2] == MoonContractType.ShadowRaid && locks[2] == MoonContractType.ShadowRaid,
                id + " the table and the locks do not hold the forced contracts before the lobby ends.");

            // The state notes each index as it leaves the store; a level can be noted twice.
            var ended = new List<int> { 1, 2, 1 };

            // A clear during the lobby leaves both to the next orbit's re-roll.
            var duringLobby = new List<int>();
            MoonContractForceRule.AddEndedOneShotKeys(duringLobby, lobbyEnd: false, ended);
            assert(duringLobby.Count == 0, id + " a clear during the lobby would take the running round's contract.");

            // The lobby ends: no force is left to drop, yet both indexes are restored the way the clear restores.
            var restore = new List<int>();
            MoonContractForceRule.AddEndedOneShotKeys(restore, lobbyEnd: true, ended);
            foreach (int key in restore)
                MoonContractForceRule.SetPick(assignments, locks, LevelIds, key, rolled, inOrbit: true, landedIndex: -1);
            assert(restore.Count == 2, id + " the ended indexes were not each listed once.");
            assert(assignments[1] == rolled && locks[1] == rolled,
                id + " the lobby ended with the used one-shot's contract still in the table or the route lock.");
            assert(assignments[2] == rolled && locks[2] == rolled,
                id + " the lobby ended with the ship-left one-shot's contract still in the table or the route lock.");

            var none = new List<int>();
            MoonContractForceRule.AddEndedOneShotKeys(none, lobbyEnd: true, new List<int>());
            assert(none.Count == 0, id + " a lobby end with no ended one-shot restored a level.");
        }
    }
}
