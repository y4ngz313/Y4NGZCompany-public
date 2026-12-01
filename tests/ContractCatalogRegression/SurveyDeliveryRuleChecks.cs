using System;
using Y4NGZCompany.Contracts.Survey;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    /// <summary>
    /// The Survey beacon delivery rule. Each row is drop ship and terminal state the host meets in a
    /// round, and the step that keeps the beacons from never arriving. MoonContractState, which reads
    /// that state from the game and spawns the beacons, needs the engine and is out of reach.
    /// </summary>
    internal static class SurveyDeliveryRuleChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            CarryingDropshipLeftUnopenedFallsBack(assert);
            VehicleOrderHoldsTheDropship(assert);
            DoorsOpenedWithoutBeaconsFallsBack(assert);
            IdleAndInFlightDropship(assert);
        }

        private static SurveyDeliveryStep Next(bool present = true, bool carrying = false, bool delivering = false, bool vehicle = false,
            bool doors = false, bool items = false, bool vehiclePending = false)
        {
            return SurveyDeliveryRule.Next(present, carrying, delivering, vehicle, doors, items, vehiclePending);
        }

        private static void Expect(Action<bool, string> assert, string row, SurveyDeliveryStep actual, SurveyDeliveryStep expected, string what)
        {
            assert(actual == expected, $"{row} {what}: expected {expected}, got {actual}");
        }

        private static void CarryingDropshipLeftUnopenedFallsBack(Action<bool, string> assert)
        {
            const string row = "[2069-C1-R1 CarryingDropshipLeftUnopenedFallsBack]";
            Expect(assert, row, Next(carrying: true), SurveyDeliveryStep.DropshipLeftWithoutBeacons,
                "The drop ship that carried the beacons left unopened");
            Expect(assert, row, Next(carrying: true, items: true), SurveyDeliveryStep.DropshipLeftWithoutBeacons,
                "A new item order must not hold the fallback once the carrying drop ship left");
        }

        private static void VehicleOrderHoldsTheDropship(Action<bool, string> assert)
        {
            const string row = "[2069-C1-R2 VehicleOrderHoldsTheDropship]";
            Expect(assert, row, Next(vehiclePending: true), SurveyDeliveryStep.VehicleHoldsDropship,
                "A pending vehicle order with no item order never lands the item ship");
            Expect(assert, row, Next(delivering: true, vehicle: true), SurveyDeliveryStep.VehicleHoldsDropship,
                "A vehicle delivery with no item order after it never lands the item ship");
            Expect(assert, row, Next(delivering: true, vehicle: true, items: true), SurveyDeliveryStep.Wait,
                "Items ordered behind a vehicle land after it, and the beacons ride them");
        }

        private static void DoorsOpenedWithoutBeaconsFallsBack(Action<bool, string> assert)
        {
            const string row = "[2069-C1-R3 DoorsOpenedWithoutBeaconsFallsBack]";
            Expect(assert, row, Next(delivering: true, doors: true), SurveyDeliveryStep.DropshipOpenedWithoutBeacons,
                "Doors opened before the beacons could spawn");
            Expect(assert, row, Next(delivering: true), SurveyDeliveryStep.Ride,
                "An early opening starts from a drop ship in flight the beacons ride");
            Expect(assert, row, Next(carrying: true, delivering: true, doors: true), SurveyDeliveryStep.DropshipOpenedWithoutBeacons,
                "The carrying drop ship opened and no beacons came out");
            Expect(assert, row, Next(carrying: true), SurveyDeliveryStep.DropshipLeftWithoutBeacons,
                "The carrying drop ship then left");
        }

        private static void IdleAndInFlightDropship(Action<bool, string> assert)
        {
            const string row = "[2069-C1-R4 IdleAndInFlightDropship]";
            Expect(assert, row, Next(delivering: true), SurveyDeliveryStep.Ride,
                "An item delivery in flight with its doors shut carries the beacons");
            Expect(assert, row, Next(carrying: true, delivering: true), SurveyDeliveryStep.Ride,
                "The carrying drop ship still in flight keeps the beacons");
            Expect(assert, row, Next(items: true), SurveyDeliveryStep.Wait,
                "An idle drop ship with items ordered lands for them; the beacons ride it");
            Expect(assert, row, Next(), SurveyDeliveryStep.RequestDropship,
                "An idle drop ship with nothing ordered is landed for the beacons");
            Expect(assert, row, Next(present: false), SurveyDeliveryStep.NoDropship,
                "A moon without a drop ship");
            Expect(assert, row, Next(present: false, carrying: true, items: true), SurveyDeliveryStep.NoDropship,
                "A moon without a drop ship whatever the latch and orders say");
        }
    }
}
