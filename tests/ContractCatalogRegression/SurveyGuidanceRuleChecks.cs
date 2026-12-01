using System;
using Y4NGZCompany.Contracts.Survey;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    /// <summary>
    /// The Survey beacon guidance rule. Each row is a beacon state a player meets in a round and what
    /// its screen points at: the main entrance outside, a site inside; and the inside flag a copy takes
    /// on a player who joins mid-round, and on a client when another player grabs it. SurveyDroneItem,
    /// which reads that state from the game and draws the arrow, needs the engine and is out of reach.
    /// </summary>
    internal static class SurveyGuidanceRuleChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            OutsideGuidesToTheEntranceAtAnyDistance(assert);
            InsideGuidesToASite(assert);
            PlacedKeepsItsSiteWhateverTheFlag(assert);
            OutsideKeepsTheEntranceAfterEverySite(assert);
            InsideStandsByAfterEverySite(assert);
            OutsideWithoutAnEntranceNeverGuidesToASite(assert);
            InsideGroundedArrowOnlyNearTheSite(assert);
            JoinedCopyTakesWhereItIs(assert);
            RemoteGrabTakesWhereItIs(assert);
        }

        private static SurveyGuide Choose(bool placed = false, bool inFactory = false, bool entrance = true, bool openSite = true)
        {
            return SurveyGuidanceRule.Choose(placed, inFactory, entrance, openSite);
        }

        private static void Expect(Action<bool, string> assert, string row, SurveyGuide actual, SurveyGuide expected, string what)
        {
            assert(actual == expected, $"{row} {what}: expected {expected}, got {actual}");
        }

        private static void OutsideGuidesToTheEntranceAtAnyDistance(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R1 OutsideGuidesToTheEntranceAtAnyDistance]";
            Expect(assert, row, Choose(), SurveyGuide.Entrance, "An outside beacon with open sites left");
            assert(SurveyGuidanceRule.ShowArrow(SurveyGuide.Entrance, anyHeld: true, flatDistance: 250f, radius: 3f),
                $"{row} A held beacon far from the entrance must show the arrow");
            assert(SurveyGuidanceRule.ShowArrow(SurveyGuide.Entrance, anyHeld: false, flatDistance: 250f, radius: 3f),
                $"{row} A grounded beacon far from the entrance must show the arrow");
        }

        private static void InsideGuidesToASite(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R2 InsideGuidesToASite]";
            Expect(assert, row, Choose(inFactory: true), SurveyGuide.Site, "An inside beacon with open sites left");
        }

        private static void PlacedKeepsItsSiteWhateverTheFlag(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R3 PlacedKeepsItsSiteWhateverTheFlag]";
            Expect(assert, row, Choose(placed: true), SurveyGuide.Site, "A placed beacon whose inside flag reads outside");
            Expect(assert, row, Choose(placed: true, entrance: false, openSite: false), SurveyGuide.Site,
                "A placed beacon with no entrance and no open site left");
        }

        private static void OutsideKeepsTheEntranceAfterEverySite(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R4 OutsideKeepsTheEntranceAfterEverySite]";
            Expect(assert, row, Choose(openSite: false), SurveyGuide.Entrance, "An outside beacon after every site is planted");
        }

        private static void InsideStandsByAfterEverySite(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R5 InsideStandsByAfterEverySite]";
            Expect(assert, row, Choose(inFactory: true, openSite: false), SurveyGuide.None, "An inside beacon after every site is planted");
            assert(!SurveyGuidanceRule.ShowArrow(SurveyGuide.None, anyHeld: true, flatDistance: 0f, radius: 10f),
                $"{row} No target must show no arrow, even held");
        }

        private static void OutsideWithoutAnEntranceNeverGuidesToASite(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R6 OutsideWithoutAnEntranceNeverGuidesToASite]";
            Expect(assert, row, Choose(entrance: false), SurveyGuide.None, "An outside beacon on a moon with no main entrance found");
        }

        private static void InsideGroundedArrowOnlyNearTheSite(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R7 InsideGroundedArrowOnlyNearTheSite]";
            assert(!SurveyGuidanceRule.ShowArrow(SurveyGuide.Site, anyHeld: false, flatDistance: 40f, radius: 8f),
                $"{row} A grounded beacon far from its site must hide the arrow");
            assert(SurveyGuidanceRule.ShowArrow(SurveyGuide.Site, anyHeld: false, flatDistance: 10f, radius: 8f),
                $"{row} A grounded beacon near its site must show the arrow");
            assert(SurveyGuidanceRule.ShowArrow(SurveyGuide.Site, anyHeld: true, flatDistance: 40f, radius: 8f),
                $"{row} A held beacon far from its site must show the arrow");
        }

        private static void JoinedCopyTakesWhereItIs(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R15 JoinedCopyTakesWhereItIs]";
            assert(SurveyGuidanceRule.JoinedCopyInFactory(carried: true, carrierInside: true, liesInside: false),
                $"{row} A beacon a player holds inside when another player joins must read inside on the joiner");
            assert(!SurveyGuidanceRule.JoinedCopyInFactory(carried: true, carrierInside: false, liesInside: true),
                $"{row} A beacon a player holds outside when another player joins must read outside, wherever the copy last lay");
            assert(SurveyGuidanceRule.JoinedCopyInFactory(carried: false, carrierInside: false, liesInside: true),
                $"{row} A beacon lying inside when a player joins must read inside on the joiner");
            assert(!SurveyGuidanceRule.JoinedCopyInFactory(carried: false, carrierInside: true, liesInside: false),
                $"{row} A beacon lying outside when a player joins must read outside on the joiner");
        }

        private static void RemoteGrabTakesWhereItIs(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R17 RemoteGrabTakesWhereItIs]";
            assert(SurveyGuidanceRule.RemoteGrabTakesWhereItIs(isServer: false, grabberIsLocal: false, sitesReady: true),
                $"{row} A beacon another player grabs must take its inside flag from where that player holds it on a client");
            assert(!SurveyGuidanceRule.RemoteGrabTakesWhereItIs(isServer: true, grabberIsLocal: false, sitesReady: true),
                $"{row} The host must keep vanilla's flag from the grabber, which it knows for every player");
            assert(!SurveyGuidanceRule.RemoteGrabTakesWhereItIs(isServer: false, grabberIsLocal: true, sitesReady: true),
                $"{row} The grabber's own machine must keep vanilla's flag, which is the grabber's own");
            assert(!SurveyGuidanceRule.RemoteGrabTakesWhereItIs(isServer: false, grabberIsLocal: false, sitesReady: false),
                $"{row} A client without its survey sites, and so its dungeon, must keep vanilla's flag");
        }
    }
}
