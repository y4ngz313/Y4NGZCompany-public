using System;
using Y4NGZCompany.ShipSystems.Surveillance;

// #1529 S1: exercise the production bezel policy without Unity or serialized listeners.
internal static class BezelButtonChecks
{
    internal static void Run()
    {
        CheckActions("PURCHASED_MAP_UNSEATED",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: true, accessButtonLive: true, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.ToggleFeed);

        CheckActions("PURCHASED_CCTV_UNSEATED",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: true, landed: true, accessButtonLive: true, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.None, expectedRed: BezelButtonAction.ToggleFeed);

        CheckActions("SEATED_BLOCKS_BEZEL_ACTIONS",
            new BezelButtonState(
                purchased: true, operatorSeated: true, claimInFlight: false,
                feedIsCctv: false, landed: true, accessButtonLive: true, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.None, expectedRed: BezelButtonAction.None);

        CheckActions("CLAIM_IN_FLIGHT_BLOCKS_BEZEL_ACTIONS",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: true,
                feedIsCctv: false, landed: true, accessButtonLive: true, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.None, expectedRed: BezelButtonAction.None);

        CheckActions("SEATED_BLOCKS_ENTRY_FALLBACK",
            new BezelButtonState(
                purchased: true, operatorSeated: true, claimInFlight: false,
                feedIsCctv: false, landed: true, accessButtonLive: false, giOwnsForeignScreen: true),
            expectedGrey: BezelButtonAction.None, expectedRed: BezelButtonAction.None);

        CheckActions("CLAIM_IN_FLIGHT_BLOCKS_GI_POWER",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: true,
                feedIsCctv: false, landed: true, accessButtonLive: true, giOwnsForeignScreen: true),
            expectedGrey: BezelButtonAction.None, expectedRed: BezelButtonAction.None);

        CheckActions("UNPURCHASED_RETAINS_VANILLA_ACTIONS",
            new BezelButtonState(
                purchased: false, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: true, accessButtonLive: true, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.GiPower);

        CheckActions("UNPURCHASED_STALE_FLAGS_RETAIN_VANILLA_ACTIONS",
            new BezelButtonState(
                purchased: false, operatorSeated: true, claimInFlight: true,
                feedIsCctv: true, landed: false, accessButtonLive: false, giOwnsForeignScreen: true),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.GiPower);

        CheckActions("MISSING_ACCESS_ENTERS_CCTV",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: true, accessButtonLive: false, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.EnterCctv);

        CheckActions("GI_FOREIGN_SCREEN_RETAINS_POWER",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: true, accessButtonLive: true, giOwnsForeignScreen: true),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.GiPower);

        CheckActions("MISSING_ACCESS_ENTRY_PRECEDES_GI_POWER",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: true, accessButtonLive: false, giOwnsForeignScreen: true),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.EnterCctv);

        CheckActions("ORBIT_MAP_CYCLES_WITHOUT_FEED_TOGGLE",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: false, accessButtonLive: true, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.None);

        CheckActions("ORBIT_CCTV_BLOCKS_BOTH_ACTIONS",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: true, landed: false, accessButtonLive: true, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.None, expectedRed: BezelButtonAction.None);

        CheckActions("ORBIT_MISSING_ACCESS_BLOCKS_ENTRY",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: false, accessButtonLive: false, giOwnsForeignScreen: false),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.None);

        CheckActions("ORBIT_MISSING_ACCESS_PRECEDES_GI_POWER",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: false, accessButtonLive: false, giOwnsForeignScreen: true),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.None);

        CheckActions("ORBIT_GI_FOREIGN_SCREEN_RETAINS_POWER",
            new BezelButtonState(
                purchased: true, operatorSeated: false, claimInFlight: false,
                feedIsCctv: false, landed: false, accessButtonLive: true, giOwnsForeignScreen: true),
            expectedGrey: BezelButtonAction.CycleRadar, expectedRed: BezelButtonAction.GiPower);

        Console.WriteLine("CCTV bezel button checks passed.");
    }

    private static void CheckActions(string row, in BezelButtonState state,
        BezelButtonAction expectedGrey, BezelButtonAction expectedRed)
    {
        BezelButtonActions actual = CctvBezelButtonPolicy.Resolve(in state);
        if (actual.Grey != expectedGrey || actual.Red != expectedRed)
            throw new InvalidOperationException(
                $"Bezel buttons (#1529) {row}: expected Grey={expectedGrey}, Red={expectedRed}; " +
                $"actual Grey={actual.Grey}, Red={actual.Red}.");

        Console.WriteLine("PASS bezel buttons: " + row);
    }
}
