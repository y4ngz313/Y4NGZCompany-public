using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Fuel;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    // #1904 D7 Fuel Only Travel: a route's credit price is cleared for one purchase or one text
    // render and put back afterwards, so no other mod's price is overwritten for good.
    internal static class FuelOnlyTravelRows
    {
        internal static void Run()
        {
            PurchaseCallClearsAndRestoresRoutePrice();
            PriceAnotherModWritesDuringTheCallStays();
            HostKeepsItsCreditsWhileActive();
            NeedsTheFuelSystem();
        }

        private static void PurchaseCallClearsAndRestoresRoutePrice()
        {
            const string row = "[1904-S1-F2 PurchaseCallClearsAndRestoresRoutePrice]";
            var confirm = new TerminalNode { buyRerouteToMoon = 4, itemCost = 700 };
            Assert(FuelOnlyTravelPolicy.IsRouteConfirm(confirm.buyRerouteToMoon), row + " A route's confirm node must be cleared for its purchase");
            Assert(!FuelOnlyTravelPolicy.IsRouteConfirm(-2), row + " A route's info node buys nothing and must not be cleared for a purchase");
            Assert(!FuelOnlyTravelPolicy.IsRouteConfirm(-1), row + " A node that is not a route must not be cleared for a purchase");
            Assert(FuelOnlyTravelPolicy.IsRouteNode(-2), row + " A route's info node must quote the free total");
            Assert(!FuelOnlyTravelPolicy.IsRouteNode(-1), row + " Text that is not a route must keep its total");

            int saved = FuelOnlyTravelPolicy.ZeroForCall(ref confirm.itemCost, true);
            Equal(0, confirm.itemCost, row + " The route must cost no credits during an active purchase");
            FuelOnlyTravelPolicy.RestoreAfterCall(ref confirm.itemCost, saved);
            Equal(700, confirm.itemCost, row + " The route's own price must come back after the purchase");

            saved = FuelOnlyTravelPolicy.ZeroForCall(ref confirm.itemCost, false);
            Equal(700, confirm.itemCost, row + " With Fuel Only Travel off the route must keep its price");
            confirm.itemCost = 0;
            FuelOnlyTravelPolicy.RestoreAfterCall(ref confirm.itemCost, saved);
            Equal(0, confirm.itemCost, row + " A purchase that cleared nothing must put nothing back");

            var company = new TerminalNode { buyRerouteToMoon = 3, itemCost = 0 };
            saved = FuelOnlyTravelPolicy.ZeroForCall(ref company.itemCost, true);
            FuelOnlyTravelPolicy.RestoreAfterCall(ref company.itemCost, saved);
            Equal(0, company.itemCost, row + " A free route must stay free");
        }

        private static void PriceAnotherModWritesDuringTheCallStays()
        {
            const string row = "[1904-S1-F3 PriceAnotherModWritesDuringTheCallStays]";
            var confirm = new TerminalNode { buyRerouteToMoon = 1, itemCost = 700 };
            int saved = FuelOnlyTravelPolicy.ZeroForCall(ref confirm.itemCost, true);
            Equal(0, confirm.itemCost, row + " An active purchase must clear the route");
            confirm.itemCost = 450;
            FuelOnlyTravelPolicy.RestoreAfterCall(ref confirm.itemCost, saved);
            Equal(450, confirm.itemCost, row + " A price another mod wrote during the purchase must not be overwritten");

            int total = 700;
            saved = FuelOnlyTravelPolicy.ZeroForCall(ref total, true);
            Equal(0, total, row + " An active render must quote the route total as free");
            FuelOnlyTravelPolicy.RestoreAfterCall(ref total, saved);
            Equal(700, FuelOnlyTravelPolicy.EffectiveRouteCredits(total, false),
                row + " Turning Fuel Only Travel off must show the original price again");
            Equal(0, FuelOnlyTravelPolicy.EffectiveRouteCredits(-5, false), row + " A negative price must still show as free");
        }

        private static void HostKeepsItsCreditsWhileActive()
        {
            const string row = "[1904-S1-F4 HostKeepsItsCreditsWhileActive]";
            Equal(1000, FuelOnlyTravelPolicy.ServerAcceptedCredits(300, 1000, true),
                row + " While active the host must keep its credits whatever total a peer sent");
            Equal(300, FuelOnlyTravelPolicy.ServerAcceptedCredits(300, 1000, false),
                row + " While off the host must apply the total the peer charged, as vanilla does");
        }

        private static void NeedsTheFuelSystem()
        {
            const string row = "[1904-S1-F5 NeedsTheFuelSystem]";
            Assert(FuelOnlyTravelPolicy.IsActive(true, true), row + " The host's setting must free routes while the fuel system is on");
            Assert(!FuelOnlyTravelPolicy.IsActive(false, true), row + " With the fuel system off the setting must do nothing");
            Assert(!FuelOnlyTravelPolicy.IsActive(true, false), row + " With the setting off routes must keep their prices");
            Equal(700, FuelOnlyTravelPolicy.EffectiveRouteCredits(700, FuelOnlyTravelPolicy.IsActive(false, true)),
                row + " With the fuel system off a route must keep its credit price");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + "\nExpected: " + expected + "\nActual: " + actual);
        }
    }
}
