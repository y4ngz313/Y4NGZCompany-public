using System;
using Y4NGZCompany.Contracts._Shared;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    /// <summary>
    /// A moon that never takes a contract shows "-" for a None assignment, and the
    /// host's verdict travels in the assignment snapshot row's flags byte. The presentation rule and
    /// the client's verdict cache run unchanged here; MoonContractState, which wires them to the
    /// netcode message and the game's levels, needs the engine and is out of reach.
    /// </summary>
    internal static class NoContractPresentationChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            NoContractMoonShowsDashAndNothingElse(assert);
            ChallengeFileHidesRewardAndPenalty(assert);
            OrdinaryNoneKeepsSalvage(assert);
            RealAssignmentOnNoContractMoonKeepsItsContract(assert);
            SnapshotFlagsCarryTheHostVerdict(assert);
            VerdictFallsBackToTheLocalRuleWithoutAHostRow(assert);
            LevelIdEqualToAnotherIndexKeepsBothVerdicts(assert);
            HostSentVerdictChangeIsReported(assert);
        }

        private static void NoContractMoonShowsDashAndNothingElse(Action<bool, string> assert)
        {
            const string row = "[1760-W14B-R1 NoContractMoonShowsDashAndNothingElse]";
            MoonContractDefinition shown = MoonContractNoContractRule.Present(MoonContractType.None, noContractLevel: true);
            assert(MoonContractNoContractRule.Applies(MoonContractType.None, true), row + " A None assignment on a no-contract moon shows no contract");
            assert(shown.DisplayName == "-" && shown.ShortName == "-",
                row + " Display and short name must be '-', got '" + shown.DisplayName + "'/'" + shown.ShortName + "'");
            assert(shown.Title.Length == 0 && shown.Briefing.Length == 0 && shown.GameplayDescription.Length == 0
                    && shown.Objective.Length == 0 && shown.Art.Length == 0,
                row + " Title, briefing, gameplay description, objective and art must be empty, not Salvage's");
            assert(MoonContractNoContractRule.EffectSummary(true, false, "+$25 CREDITS").Length == 0,
                row + " A reward or penalty summary must not show on a no-contract moon");
        }

        private static void OrdinaryNoneKeepsSalvage(Action<bool, string> assert)
        {
            const string row = "[1760-W14B-R2 OrdinaryNoneKeepsSalvage]";
            MoonContractDefinition salvage = MoonContractCatalog.Get(MoonContractType.None);
            MoonContractDefinition shown = MoonContractNoContractRule.Present(MoonContractType.None, noContractLevel: false);
            assert(!MoonContractNoContractRule.Applies(MoonContractType.None, false), row + " An ordinary moon without a contract is not a no-contract moon");
            assert(shown.DisplayName == "Salvage" && shown.ShortName == "Salvage" && shown.Title == "SALVAGE",
                row + " An ordinary None must still read Salvage, got '" + shown.DisplayName + "'");
            assert(shown.Briefing == salvage.Briefing && shown.GameplayDescription == salvage.GameplayDescription
                    && shown.Objective == salvage.Objective,
                row + " An ordinary None keeps every Salvage text");
            assert(MoonContractNoContractRule.EffectSummary(false, false, "QUOTA -15%") == "QUOTA -15%",
                row + " An ordinary moon keeps its summary");
        }

        private static void ChallengeFileHidesRewardAndPenalty(Action<bool, string> assert)
        {
            const string row = "[1955-S10-R1 ChallengeFileHidesRewardAndPenalty]";
            assert(MoonContractNoContractRule.EffectSummary(false, true, "QUOTA -15%").Length == 0,
                row + " A challenge file must not show a reward");
            assert(MoonContractNoContractRule.EffectSummary(false, true, "-$25 CREDITS").Length == 0,
                row + " A challenge file must not show a penalty");
            assert(MoonContractNoContractRule.EffectSummary(true, true, "QUOTA -15%").Length == 0,
                row + " A no-contract moon on a challenge file shows nothing");
            assert(MoonContractNoContractRule.EffectSummary(false, false, "QUOTA -15%") == "QUOTA -15%"
                    && MoonContractNoContractRule.EffectSummary(false, false, "-$25 CREDITS") == "-$25 CREDITS",
                row + " A normal moon keeps its reward and penalty");
        }

        private static void RealAssignmentOnNoContractMoonKeepsItsContract(Action<bool, string> assert)
        {
            const string row = "[1760-W14B-R3 RealAssignmentOnNoContractMoonKeepsItsContract]";
            foreach (MoonContractType type in Enum.GetValues(typeof(MoonContractType)))
            {
                if (type == MoonContractType.None)
                    continue;

                MoonContractDefinition catalog = MoonContractCatalog.Get(type);
                MoonContractDefinition shown = MoonContractNoContractRule.Present(type, noContractLevel: true);
                assert(!MoonContractNoContractRule.Applies(type, true),
                    row + " " + type + " assigned by the host must never be hidden by the no-contract verdict");
                assert(shown.DisplayName == catalog.DisplayName && shown.ShortName == catalog.ShortName
                        && shown.Title == catalog.Title && shown.Briefing == catalog.Briefing && shown.Art == catalog.Art,
                    row + " " + type + " must keep its catalogue presentation, got '" + shown.DisplayName + "'");
            }
        }

        private static void SnapshotFlagsCarryTheHostVerdict(Action<bool, string> assert)
        {
            const string row = "[1760-W14B-R4 SnapshotFlagsCarryTheHostVerdict]";
            assert(MoonContractNoContractRule.EncodeRowFlags(locked: true, noContract: false) == 1,
                row + " The lock bit stays bit 0");
            var client = new MoonContractNoContractVerdicts();
            foreach (bool locked in new[] { false, true })
            {
                foreach (bool hostVerdict in new[] { false, true })
                {
                    string subject = row + " locked=" + locked + " host=" + hostVerdict;
                    byte wire = MoonContractNoContractRule.EncodeRowFlags(locked, hostVerdict);
                    assert(MoonContractNoContractRule.IsLocked(wire) == locked, subject + ": the lock bit must round-trip on its own");
                    assert(MoonContractNoContractRule.IsNoContract(wire) == hostVerdict, subject + ": the verdict bit must round-trip on its own");

                    // A new snapshot replaces the cache whole. Index 4's level has levelID 71; the level
                    // is found by its index, or by its levelID alone when it has no index.
                    client.Clear();
                    client.Record(4, 71, wire);
                    bool localVerdict = !hostVerdict;
                    foreach ((int index, int levelId) in new[] { (4, 71), (-1, 71) })
                    {
                        bool shown = client.TryGetRemoteVerdict(true, index, levelId, out bool remote) ? remote : localVerdict;
                        assert(shown == hostVerdict,
                            subject + " index=" + index + " levelID=" + levelId + ": a client whose own rule says " + localVerdict + " must show the host's verdict");
                    }
                }
            }
        }

        private static void VerdictFallsBackToTheLocalRuleWithoutAHostRow(Action<bool, string> assert)
        {
            const string row = "[1760-W14B-R5 VerdictFallsBackToTheLocalRuleWithoutAHostRow]";
            var verdicts = new MoonContractNoContractVerdicts();
            assert(!verdicts.TryGetRemoteVerdict(true, 3, 3, out _),
                row + " Before the first snapshot a client has no host row and uses its own rule");

            verdicts.Record(3, 3, MoonContractNoContractRule.EncodeRowFlags(false, true));
            assert(!verdicts.TryGetRemoteVerdict(false, 3, 3, out _),
                row + " The host and solo play always use their fresh local rule, never a cached row");

            verdicts.Clear();
            verdicts.Record(5, -1, MoonContractNoContractRule.EncodeRowFlags(false, false));
            assert(!verdicts.TryGetRemoteVerdict(true, 3, 3, out _),
                row + " A snapshot without the level's row must not keep the previous snapshot's verdict");
            assert(verdicts.TryGetRemoteVerdict(true, 5, -1, out bool five) && !five,
                row + " A row with the verdict bit clear reads false");
        }

        private static void LevelIdEqualToAnotherIndexKeepsBothVerdicts(Action<bool, string> assert)
        {
            const string row = "[1760-W14B-R7 LevelIdEqualToAnotherIndexKeepsBothVerdicts]";
            // Index 0 is a no-contract moon with levelID 10; index 1 is an ordinary moon with levelID 0,
            // the same number as the first moon's index.
            var client = new MoonContractNoContractVerdicts();
            client.Record(0, 10, MoonContractNoContractRule.EncodeRowFlags(false, true));
            client.Record(1, 0, MoonContractNoContractRule.EncodeRowFlags(false, false));
            assert(client.TryGetRemoteVerdict(true, 0, 10, out bool first) && first,
                row + " The host's no-contract moon at index 0 must keep its verdict after a later row's levelID 0");
            assert(client.TryGetRemoteVerdict(true, 1, 0, out bool second) && !second,
                row + " The ordinary moon at index 1 must read its own row");
            assert(client.TryGetRemoteVerdict(true, -1, 10, out bool firstById) && firstById,
                row + " By levelID alone, levelID 10 is the no-contract moon");
            assert(client.TryGetRemoteVerdict(true, -1, 0, out bool secondById) && !secondById,
                row + " By levelID alone, levelID 0 is the ordinary moon, not index 0");
        }

        private static void HostSentVerdictChangeIsReported(Action<bool, string> assert)
        {
            const string row = "[1760-W14B-R8 HostSentVerdictChangeIsReported]";
            byte no = MoonContractNoContractRule.EncodeRowFlags(false, true);
            byte ordinary = MoonContractNoContractRule.EncodeRowFlags(false, false);
            var sent = new MoonContractNoContractVerdicts();
            assert(!sent.Record(2, 2, ordinary), row + " A first ordinary verdict is no change");
            assert(sent.Record(3, 3, no), row + " A first no-contract verdict is a change");
            assert(!sent.Record(3, 3, no), row + " Re-sending the same verdict reports no change");

            // The host first sees a drop-off desk on index 2 after landing.
            assert(sent.Record(2, 2, no), row + " A verdict turning on is a change");
            assert(sent.Record(2, 2, ordinary), row + " A verdict turning back off is a change");
        }
    }
}
