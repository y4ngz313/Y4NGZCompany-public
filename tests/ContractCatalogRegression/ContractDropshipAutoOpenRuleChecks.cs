using System;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.Survey;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    /// <summary>
    /// The contract drop ship self-open rule. Each row is a landed drop ship's state and frame time on
    /// the host, and whether its doors open before vanilla sends it away at 30 s; the last row is when
    /// the Survey beacons count as its contract cargo. The Harmony prefix, which reads that state from
    /// the game and opens the doors, needs the engine and is out of reach.
    /// </summary>
    internal static class ContractDropshipAutoOpenRuleChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            ShutBeforeTheLead(assert);
            OpensOnReachingTheLead(assert);
            LongFrameOpensBeforeTheLeave(assert);
            OpenDoorsStayAsTheyAre(assert);
            NotLandedStaysShut(assert);
            VehicleDeliveryKeepsVanilla(assert);
            PlainPurchasesKeepVanilla(assert);
            SurveyBeaconsWithoutSitesAreNotCargo(assert);
        }

        private static bool ShouldOpen(float shipTimer, float deltaTime = 0.016f, bool landed = true, bool doors = false,
            bool vehicle = false, bool cargo = true)
        {
            return ContractDropshipAutoOpenRule.ShouldOpen(landed, doors, vehicle, cargo, shipTimer, deltaTime);
        }

        private static void ShutBeforeTheLead(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R8 ShutBeforeTheLead]";
            assert(!ShouldOpen(24.9f, deltaTime: 0f), $"{row} 24.9 s with contract cargo must stay shut");
            assert(!ShouldOpen(24.9f), $"{row} 24.9 s plus a 60 fps frame must stay shut");
        }

        private static void OpensOnReachingTheLead(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R9 OpensOnReachingTheLead]";
            assert(ShouldOpen(25f, deltaTime: 0f), $"{row} 25 s with contract cargo must open");
            assert(ShouldOpen(24.99f), $"{row} the frame that carries the timer to 25 s must open");
        }

        private static void LongFrameOpensBeforeTheLeave(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R10 LongFrameOpensBeforeTheLeave]";
            assert(ShouldOpen(24f, deltaTime: 7f), $"{row} one frame jumping 24 -> 31 s must open before vanilla's leave check");
        }

        private static void OpenDoorsStayAsTheyAre(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R11 OpenDoorsStayAsTheyAre]";
            assert(!ShouldOpen(26f, doors: true), $"{row} doors already open must not open again");
        }

        private static void NotLandedStaysShut(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R12 NotLandedStaysShut]";
            assert(!ShouldOpen(26f, landed: false), $"{row} a drop ship in flight must not open");
        }

        private static void VehicleDeliveryKeepsVanilla(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R13 VehicleDeliveryKeepsVanilla]";
            assert(!ShouldOpen(26f, vehicle: true), $"{row} a vehicle delivery must not open itself");
        }

        private static void PlainPurchasesKeepVanilla(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R14 PlainPurchasesKeepVanilla]";
            assert(!ShouldOpen(29.9f, cargo: false), $"{row} a drop ship with only purchases aboard must keep vanilla's timing");
        }

        private static void SurveyBeaconsWithoutSitesAreNotCargo(Action<bool, string> assert)
        {
            const string row = "[2159-S3-R16 SurveyBeaconsWithoutSitesAreNotCargo]";
            assert(!SurveyDeliveryRule.AwaitDropship(sitesReady: false, carrying: true, delivered: false, shipFallbackSpent: false),
                $"{row} a drop ship that opened before this round's survey sites existed must not leave beacons counted aboard");
            assert(SurveyDeliveryRule.AwaitDropship(sitesReady: true, carrying: true, delivered: false, shipFallbackSpent: false),
                $"{row} beacons riding a drop ship once the sites exist must count aboard");
            assert(!SurveyDeliveryRule.AwaitDropship(sitesReady: true, carrying: true, delivered: true, shipFallbackSpent: false),
                $"{row} beacons already handed over must not count aboard");
            assert(!SurveyDeliveryRule.AwaitDropship(sitesReady: true, carrying: true, delivered: false, shipFallbackSpent: true),
                $"{row} beacons left in the ship must not count aboard");
        }
    }
}
