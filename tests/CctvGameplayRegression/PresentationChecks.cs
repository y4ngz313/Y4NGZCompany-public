using System;
using Y4NGZCompany.Facility.Security;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

internal static class PresentationChecks
{
    internal static void Run()
    {
        Check(CctvRevealPolicy.Radius(CctvRevealCategory.Item, false) < CctvRevealPolicy.Radius(CctvRevealCategory.Teammate, false), "Items have the tightest aim gate");
        Check(CctvRevealPolicy.Radius(CctvRevealCategory.Teammate, false) < CctvRevealPolicy.Radius(CctvRevealCategory.Enemy, false), "Teammate gate precedes enemy");
        Check(CctvRevealPolicy.Radius(CctvRevealCategory.Enemy, false) < CctvRevealPolicy.Radius(CctvRevealCategory.Objective, false), "Objectives have widest gate");
        foreach (CctvRevealCategory category in Enum.GetValues<CctvRevealCategory>())
        {
            float enter = CctvRevealPolicy.Radius(category, false);
            float mid = enter * 1.1f;
            Check(!CctvRevealPolicy.Eligible(category, false, mid, true, 2f, 40f), "Outside enter radius remains hidden");
            Check(CctvRevealPolicy.Eligible(category, true, mid, true, 2f, 40f), "Hysteresis holds an acquired target");
            Check(!CctvRevealPolicy.Eligible(category, true, 0f, false, 2f, 40f), "Occlusion defeats acquisition");
        }
        Check(!CctvRevealPolicy.Eligible(CctvRevealCategory.Item, false, 0f, true, 1f, 99f), "Large unzoomed item is unidentified");
        Check(!CctvRevealPolicy.Eligible(CctvRevealCategory.Item, false, 0f, true, 2f, 31f), "Small zoomed item is unidentified");
        Check(CctvRevealPolicy.Eligible(CctvRevealCategory.Item, true, 0f, true, 2f, 25f), "Identified item retains down to 24px");
        Check(!CctvRevealPolicy.Eligible(CctvRevealCategory.Item, true, 0f, true, 2f, 23f), "Item loses identity below retain size");
        float alpha = CctvRevealPolicy.Fade(0f, true, 0.06f);
        Near(alpha, 0.5f, "Halfway through fade in");
        alpha = CctvRevealPolicy.Fade(alpha, false, 0.045f);
        Near(alpha, 0.25f, "Reversal starts from current opacity");
        Near(CctvRevealPolicy.Fade(alpha, true, 0.03f), 0.5f, "Second reversal has no reset");
        Near(CctvRevealPolicy.Fade(0f, true, 1f), 1f, "Hitch clamps opacity");
        Near(CctvRevealPolicy.Fade(1f, false, 1f), 0f, "Fade out clamps opacity");
        float previous = -1f;
        for (int i = 0; i <= 1000; i++)
        {
            float value = CctvIntroTiming.Ease(i / 1000f);
            Check(value >= previous - 0.000001f && value <= 1.000001f, "Eye path never reverses or overshoots");
            previous = value;
        }
        Near(CctvIntroTiming.Ease(0f), 0f, "Exact entry seam");
        Near(CctvIntroTiming.Ease(1f), 1f, "Exact arrival seam");
        Check(CctvIntroTiming.Ease(0.001f) / 0.001f < 0.001f, "Near-zero initial velocity");
        Near(CctvIntroTiming.ClipSeconds(CctvIntroTiming.Duration, 1.1f), 1.1f, "Camera/hand arrival share duration");
        Check(CctvDeviceCommandPolicy.Decide(" Unlock ", true, false, true, false, false) == CctvDeviceAction.OpenDoor, "Unlock opens coded door");
        Check(CctvDeviceCommandPolicy.Decide("unlock", true, true, true, false, false) == CctvDeviceAction.AlreadyOpen, "Repeated unlock never closes or charges");
        Check(CctvDeviceCommandPolicy.Decide("unlock", true, false, false, false, false) == CctvDeviceAction.Unpowered, "Unpowered door rejected");
        Check(CctvDeviceCommandPolicy.Decide("disable", false, false, true, false, true) == CctvDeviceAction.DisableTurret, "Disable active turret");
        Check(CctvDeviceCommandPolicy.Decide("disable", false, false, true, true, true) == CctvDeviceAction.Cooldown, "Cooldown blocks repeated event");
        Check(CctvDeviceCommandPolicy.Decide("unlock", false, false, true, false, true) == CctvDeviceAction.Invalid, "Door command cannot actuate turret");
        Check(CctvDeviceCommandPolicy.Decide("close", true, true, true, false, false) == CctvDeviceAction.Invalid, "Unsupported command rejected");
        HeatStripStateTable();
    }
    private static void HeatStripStateTable()
    {
        (string Name, SecurityProfile Profile, HeatStripMode Mode, string Text, HeatPip P1, HeatPip P2, HeatPip P3, HeatPip P4)[] rows =
        {
            ("Unknown", SecurityProfile.Unknown, HeatStripMode.Inactive, "INACTIVE", HeatPip.Locked, HeatPip.Locked, HeatPip.Locked, HeatPip.Locked),
            ("Unknown overrides flags", new SecurityProfile(false, true, "S", 4, 0, 100f, true, true),
                HeatStripMode.Inactive, "INACTIVE", HeatPip.Locked, HeatPip.Locked, HeatPip.Locked, HeatPip.Locked),
            ("Inactive overrides flags", new SecurityProfile(true, false, "S", 4, 0, 100f, true, true),
                HeatStripMode.Inactive, "INACTIVE", HeatPip.Locked, HeatPip.Locked, HeatPip.Locked, HeatPip.Locked),
            ("Tier zero cap two", new SecurityProfile(true, true, "D", 2, 0, 0f, false, false),
                HeatStripMode.Active, "RISK D", HeatPip.Empty, HeatPip.Empty, HeatPip.Locked, HeatPip.Locked),
            ("Below first tier", new SecurityProfile(true, true, "D", 2, 0, 24.99f, false, false),
                HeatStripMode.Active, "RISK D", HeatPip.Empty, HeatPip.Empty, HeatPip.Locked, HeatPip.Locked),
            ("Tier one cap two", new SecurityProfile(true, true, "C", 2, 0, 25f, false, false),
                HeatStripMode.Active, "RISK C", HeatPip.Filled, HeatPip.Empty, HeatPip.Locked, HeatPip.Locked),
            ("Tier two cap two", new SecurityProfile(true, true, "B", 2, 0, 50f, false, false),
                HeatStripMode.Active, "RISK B", HeatPip.Filled, HeatPip.Filled, HeatPip.Locked, HeatPip.Locked),
            ("Tier three above cap", new SecurityProfile(true, true, "A", 2, 0, 75f, false, false),
                HeatStripMode.Active, "RISK A", HeatPip.Filled, HeatPip.Filled, HeatPip.Locked, HeatPip.Locked),
            ("Tier four above cap", new SecurityProfile(true, true, "S", 2, 0, 100f, false, false),
                HeatStripMode.Active, "RISK S", HeatPip.Filled, HeatPip.Filled, HeatPip.Locked, HeatPip.Locked),
            ("Negative heat clamps", new SecurityProfile(true, true, "D", 2, 0, -25f, false, false),
                HeatStripMode.Active, "RISK D", HeatPip.Empty, HeatPip.Empty, HeatPip.Locked, HeatPip.Locked),
            ("Excess heat clamps", new SecurityProfile(true, true, "S", 2, 0, 150f, false, false),
                HeatStripMode.Active, "RISK S", HeatPip.Filled, HeatPip.Filled, HeatPip.Locked, HeatPip.Locked),
            ("Full cap leaves room", new SecurityProfile(true, true, "S", 4, 0, 25f, false, false),
                HeatStripMode.Active, "RISK S", HeatPip.Filled, HeatPip.Empty, HeatPip.Empty, HeatPip.Empty),
            ("Shutdown keeps heat", new SecurityProfile(true, true, "B", 2, 0, 50f, true, false),
                HeatStripMode.Shutdown, "SHUTDOWN", HeatPip.Filled, HeatPip.Filled, HeatPip.Locked, HeatPip.Locked),
            ("Security off keeps cap", new SecurityProfile(true, true, "D", 2, 0, 0f, false, true),
                HeatStripMode.SecurityOff, "SECURITY OFF", HeatPip.Empty, HeatPip.Empty, HeatPip.Locked, HeatPip.Locked),
            ("Security off wins shutdown", new SecurityProfile(true, true, "A", 2, 0, 75f, true, true),
                HeatStripMode.SecurityOff, "SECURITY OFF", HeatPip.Filled, HeatPip.Filled, HeatPip.Locked, HeatPip.Locked),
            ("Unknown risk letter", new SecurityProfile(true, true, "X", 2, 0, 25f, false, false),
                HeatStripMode.Active, "RISK ?", HeatPip.Filled, HeatPip.Empty, HeatPip.Locked, HeatPip.Locked),
            ("Null risk letter", new SecurityProfile(true, true, null, 2, 0, 25f, false, false),
                HeatStripMode.Active, "RISK ?", HeatPip.Filled, HeatPip.Empty, HeatPip.Locked, HeatPip.Locked)
        };
        foreach (var row in rows)
        {
            HeatStripView view = CctvHeatStripModel.Build(row.Profile);
            Check(view.Mode == row.Mode, "Heat strip mode: " + row.Name);
            Check(string.Equals(view.StateText, row.Text, StringComparison.Ordinal), "Heat strip text: " + row.Name);
            Check(view[0] == row.P1 && view[1] == row.P2 && view[2] == row.P3 && view[3] == row.P4,
                "Heat strip pips: " + row.Name);
        }
        Console.WriteLine("CCTV security heat strip state table passed.");
    }

    private static void Near(float actual, float expected, string message) => Check(Math.Abs(actual - expected) < 0.00001f, message);
}
