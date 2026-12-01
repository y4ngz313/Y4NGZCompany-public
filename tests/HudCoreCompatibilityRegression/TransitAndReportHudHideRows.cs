using System;
using System.IO;
using BepInEx.Configuration;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Modules.Hud;
using Y4NGZUI;

// [Hide HUD] During Landing, Takeoff And Report: one Y4NGZUI entry over a real ConfigFile and its three readers. The
// landing and the takeoff are HudShipTransitWindow given HudVisibilitySettings.HidesHudDuringTransitAndReport at each
// edge, as HudHideHolds passes it; the report is ContractReportHudHold given ContractReportHudSetting.HidesHud each report
// frame, as SuppressRoundEndHudChromeObjects passes it. The entry reaches Contracted through Core's
// TransitAndReportHudHideSignal; UiPlugin is plugin-only, so these rows publish it the way UiPlugin does (the value at
// bind, then every change of the entry, and Reset at teardown). Every message starts with its row id (TR1:).
internal static class TransitAndReportHudHideRows
{
    private const float Seconds = 0.35f;
    private const string Transit = HudShipTransitWindow.Holder;
    private const string Report = HudSuppressionHolders.RoundEndReport;

    private static bool Setting => HudVisibilitySettings.HidesHudDuringTransitAndReport;

    internal static void Run(Action<bool, string> check)
    {
        TransitAndReportHudHideSignal.Reset();
        check(ContractReportHudSetting.HidesHud && !TransitAndReportHudHideSignal.IsPublished,
            "TR1: with nothing published (no Y4NGZUI) Contracted's report reads the setting's default and hides the HUD.");

        string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
        var config = new ConfigFile(Path.Combine(root, "TransitAndReportHudHideRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
        {
            SaveOnConfigSet = false,
        };
        // Process-once: an earlier row's binding stands.
        HudVisibilitySettings.BindConfig(config);
        ConfigEntry<bool> entry = HudVisibilitySettings.HideHudDuringTransitAndReport;
        entry.Value = (bool)entry.DefaultValue;
        EventHandler publish = (sender, args) => TransitAndReportHudHideSignal.Set(entry.Value);
        entry.SettingChanged += publish;
        TransitAndReportHudHideSignal.Set(entry.Value);
        try
        {
            FreshEntryHidesForAllThree(check, entry);
            OffKeepsTheHudForAllThree(check, entry);
            EveryEdgeAndFrameReadsTheEntry(check, entry);
        }
        finally
        {
            entry.Value = (bool)entry.DefaultValue;
            entry.SettingChanged -= publish;
            TransitAndReportHudHideSignal.Reset();
        }

        entry.Value = false;
        check(ContractReportHudSetting.HidesHud && !TransitAndReportHudHideSignal.IsPublished,
            "TR5: after the publisher's teardown Contracted reads the default again and an entry change no longer reaches it.");
        entry.Value = (bool)entry.DefaultValue;
    }

    // A fresh cfg binds the one setting on, and the landing, the takeoff and the report each hide the HUD.
    private static void FreshEntryHidesForAllThree(Action<bool, string> check, ConfigEntry<bool> entry)
    {
        var fixture = new HudHideHoldRows.Fixture();
        var window = new HudShipTransitWindow();
        var hold = new ContractReportHudHold();
        bool fresh = entry.Value && (bool)entry.DefaultValue && Setting && ContractReportHudSetting.HidesHud;
        bool landing = window.BeginLanding(fixture.Hud, Setting, Seconds) && fixture.AllHeld(Transit);
        window.Reset();
        bool takeoff = window.BeginTakeoff(fixture.Hud, Setting, Seconds) && fixture.AllHeld(Transit);
        window.Reset();
        bool report = ReportFrame(hold, fixture) && fixture.AllHeld(Report);
        hold.ReleaseAll(0f);
        HudSuppressionFader.Advance(Seconds);
        check(fresh && landing && takeoff && report && fixture.NoneHeld(Transit) && fixture.NoneHeld(Report),
            "TR2: a fresh [Hide HUD] During Landing, Takeoff And Report is on, and the landing, the takeoff and Contracted's report each take every stock group.");
    }

    // Off: Contracted reads off through Core, and no reader takes a hold or writes a stock group.
    private static void OffKeepsTheHudForAllThree(Action<bool, string> check, ConfigEntry<bool> entry)
    {
        entry.Value = false;
        var fixture = new HudHideHoldRows.Fixture();
        var window = new HudShipTransitWindow();
        var hold = new ContractReportHudHold();
        bool signal = TransitAndReportHudHideSignal.IsPublished && !TransitAndReportHudHideSignal.Hide
            && !ContractReportHudSetting.HidesHud;
        bool nothing = !window.BeginLanding(fixture.Hud, Setting, Seconds) && !window.BeginTakeoff(fixture.Hud, Setting, Seconds)
            && !ReportFrame(hold, fixture) && !hold.HasClaims;
        check(signal && nothing && !window.HidesGameplayLayers && fixture.NoneHeld(Transit) && fixture.NoneHeld(Report)
                && fixture.Untouched(),
            "TR3: with [Hide HUD] During Landing, Takeoff And Report off, Contracted reads off through Core, and neither the landing, the takeoff nor the report takes a hold or writes a stock group.");
        hold.ReleaseAll(0f);
        window.Reset();
        entry.Value = true;
    }

    // Each landing and takeoff edge and each report frame reads the entry: a change mid-round, a theme switch between
    // edges and a round reset before the next landing leave every reader on the entry's current value.
    private static void EveryEdgeAndFrameReadsTheEntry(Action<bool, string> check, ConfigEntry<bool> entry)
    {
        HudTheme theme = UiThemeState.RequestedHudTheme;
        HudTheme other = theme == HudTheme.Hairline ? HudTheme.Vanilla : HudTheme.Hairline;
        var fixture = new HudHideHoldRows.Fixture();
        var window = new HudShipTransitWindow();
        var hold = new ContractReportHudHold();
        try
        {
            entry.Value = true;
            bool landed = window.BeginLanding(fixture.Hud, Setting, Seconds) && fixture.AllHeld(Transit);
            window.QuotaVisibleSet(true, Seconds);
            HudSuppressionFader.Advance(Seconds);

            // Off mid-round, then a theme switch: the takeoff and the report keep the HUD.
            entry.Value = false;
            UiThemeState.PublishHudTheme(other);
            bool offAfterSwitch = !window.BeginTakeoff(fixture.Hud, Setting, Seconds) && !ReportFrame(hold, fixture)
                && fixture.NoneHeld(Transit) && fixture.NoneHeld(Report);

            // On again before the round ends: the report's next frame hides the HUD.
            entry.Value = true;
            bool reportHides = ReportFrame(hold, fixture) && fixture.AllHeld(Report);
            hold.ReleaseAll(0f);

            // The round resets (SetShipReadyToLand), and the next landing reads the entry again, on and then off.
            window.Reset();
            UiThemeState.PublishHudTheme(theme);
            bool nextOn = window.BeginLanding(fixture.Hud, Setting, Seconds) && fixture.AllHeld(Transit);
            window.Reset();
            entry.Value = false;
            bool nextOff = !window.BeginLanding(fixture.Hud, Setting, Seconds) && fixture.NoneHeld(Transit);
            HudSuppressionFader.Advance(Seconds);
            check(landed && offAfterSwitch && reportHides && nextOn && nextOff,
                "TR4: the landing, the takeoff and the report must follow [Hide HUD] During Landing, Takeoff And Report as it is at each edge and report frame, through a theme switch and a round reset.");
        }
        finally
        {
            hold.ReleaseAll(0f);
            window.Reset();
            UiThemeState.PublishHudTheme(theme);
            entry.Value = true;
        }
    }

    // One report frame as SuppressRoundEndHudChromeObjects runs it: the setting, then a claim on each stock group.
    private static bool ReportFrame(ContractReportHudHold hold, HudHideHoldRows.Fixture fixture)
    {
        bool enabled = hold.SetEnabled(ContractReportHudSetting.HidesHud, Seconds);
        foreach (HUDElement element in fixture.Elements)
            hold.ClaimGroup(element.canvasGroup, element, Seconds);
        return enabled;
    }
}
