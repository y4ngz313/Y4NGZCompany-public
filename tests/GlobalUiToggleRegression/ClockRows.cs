using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>Executes the production day-bar model and ownership policies without a Unity HUD.</summary>
    internal static class ClockRows
    {
        private const float EighteenHourDayMinutes = 18f * 60f;

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                ScheduledStartAndElapsedDay(assert);
                WarningStartsAtTenPm(assert);
                LiveDayLengthChangesNormalizedClockFraction(assert);
                MidnightClampsTheScheduledBar(assert);
                LeavingIconDoesNotBecomeADeadline(assert);
                ClockVisibilityAndOwnerLossHideChrome(assert);
                GeneralImprovementsYieldsOnlyForClockOptions(assert);
                ClockOwnerChangesWhileNotificationsStayOurs(assert);
            }
            finally
            {
                ResetOwnership();
            }
        }

        private static void ScheduledStartAndElapsedDay(Action<bool, string> assert)
        {
            ClockFrame before = AtMinutes(99f);
            ClockFrame start = AtMinutes(100f);
            ClockFrame midday = AtMinutes(590f);
            assert(before.Visible && Nearly(before.Progress, 0f) && !before.Warning
                && start.Visible && Nearly(start.Progress, 0f) && !start.Warning
                && midday.Visible && Nearly(midday.Progress, 0.5f) && !midday.Warning,
                "C1: the 7:40 AM scheduled day bar must start empty, stay empty before 7:40, "
                + "and reach half at 3:50 PM (not use raw normalized day fraction).");
        }

        private static void LiveDayLengthChangesNormalizedClockFraction(Action<bool, string> assert)
        {
            ClockFrame normal = ClockViewModel.Sample(590f / (60f * 18f), 18f, true, false, true);
            ClockFrame shortened = ClockViewModel.Sample(590f / (60f * 16f), 16f, true, false, true);
            assert(normal.Visible && shortened.Visible && Nearly(normal.Progress, 0.5f)
                && Nearly(shortened.Progress, normal.Progress),
                "C10: sample the live number of daylight hours when calculating scheduled clock progress.");
        }

        private static void WarningStartsAtTenPm(Action<bool, string> assert)
        {
            ClockFrame before = AtMinutes(959f);
            ClockFrame boundary = AtMinutes(960f);
            assert(before.Visible && !before.Warning && boundary.Visible && boundary.Warning
                && boundary.Progress > before.Progress && boundary.Progress < 1f,
                "C2: scheduled clock warning must switch on at 10:00 PM, not at 9:59 PM or only at midnight.");
        }

        private static void MidnightClampsTheScheduledBar(Action<bool, string> assert)
        {
            ClockFrame midnight = AtMinutes(1080f);
            ClockFrame beyond = AtMinutes(1140f);
            assert(midnight.Visible && midnight.Warning && Nearly(midnight.Progress, 1f)
                && beyond.Visible && beyond.Warning && Nearly(beyond.Progress, 1f),
                "C3: the scheduled bar must be full at midnight and stay clamped past midnight.");
        }

        private static void LeavingIconDoesNotBecomeADeadline(Action<bool, string> assert)
        {
            ClockFrame ordinary = ClockViewModel.Sample(300f / EighteenHourDayMinutes, 18f, true, false, true);
            ClockFrame earlyIcon = ClockViewModel.Sample(300f / EighteenHourDayMinutes, 18f, true, true, true);
            assert(ordinary.Visible && !ordinary.Leaving && !ordinary.Warning
                && earlyIcon.Visible && earlyIcon.Leaving && !earlyIcon.Warning
                && Nearly(earlyIcon.Progress, ordinary.Progress),
                "C4: an early visible departure icon must set Leaving without advancing the scheduled day bar "
                + "or claiming a 10 PM warning.");
        }

        private static void ClockVisibilityAndOwnerLossHideChrome(Action<bool, string> assert)
        {
            ClockFrame hidden = ClockViewModel.Sample(960f / EighteenHourDayMinutes, 18f, false, true, true);
            ClockFrame yielded = ClockViewModel.Sample(960f / EighteenHourDayMinutes, 18f, true, true, false);
            assert(!hidden.Visible && !hidden.Warning && !hidden.Leaving,
                "C5a: when vanilla hides its clock, the chrome and departure cues must disappear.");
            assert(!yielded.Visible && !yielded.Warning && !yielded.Leaving,
                "C5b: when Clock ownership is lost, chrome must disappear even if vanilla's clock is visible.");
        }

        private static void GeneralImprovementsYieldsOnlyForClockOptions(Action<bool, string> assert)
        {
            bool installed = true;
            bool alwaysShow = false;
            bool twentyFourHour = false;
            StartClockOwnership(() => ClockOwnership.GeneralImprovementsActive(installed, alwaysShow, twentyFourHour));

            bool disabled = ClockOwnership.Owned;
            twentyFourHour = true;
            HudSurfaceOwnership.Resolve();
            bool formatEnabled = HudSurfaceOwnership.OwnerOf(HudSurface.Clock) ==
                HudSurfaceOwner.ThirdParty(ClockOwnership.GeneralImprovementsGuid);
            twentyFourHour = false;
            alwaysShow = true;
            HudSurfaceOwnership.Resolve();
            bool visibilityEnabled = !ClockOwnership.Owned;
            installed = false;
            HudSurfaceOwnership.Resolve();
            bool absent = ClockOwnership.Owned;
            assert(disabled && formatEnabled && visibilityEnabled && absent,
                "C6: GeneralImprovements must yield Clock only while installed with AlwaysShowClock "
                + "or TwentyFourHourClock enabled, not merely because the plugin exists.");
        }

        private static void ClockOwnerChangesWhileNotificationsStayOurs(Action<bool, string> assert)
        {
            bool externalClockEnabled = false;
            HudSurfaceMode clockMode = HudSurfaceMode.Auto;
            ResetOwnership();
            HudSurfaceOwnership.ModeProvider = surface =>
                surface == HudSurface.Clock ? clockMode : HudSurfaceMode.Auto;
            ClockOwnership.RegisterKnownOwners(() => externalClockEnabled);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();

            bool ours = StatusTextCoverageGate.ClockChromeActive
                && StatusTextCoverageGate.NotificationQueueActive;
            externalClockEnabled = true;
            HudSurfaceOwnership.Resolve();
            bool yielded = !StatusTextCoverageGate.ClockChromeActive
                && StatusTextCoverageGate.NotificationQueueActive;
            clockMode = HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            bool forced = StatusTextCoverageGate.ClockChromeActive
                && StatusTextCoverageGate.NotificationQueueActive;
            clockMode = HudSurfaceMode.Auto;
            externalClockEnabled = false;
            HudSurfaceOwnership.Resolve();
            bool returned = StatusTextCoverageGate.ClockChromeActive
                && StatusTextCoverageGate.NotificationQueueActive;
            assert(ours && yielded && forced && returned,
                "C7: Clock Auto must hand ownership to an active clock mod, Clock On must override it, "
                + "and disabling the mod must return ownership without interrupting Notifications.");
        }

        private static void StartClockOwnership(Func<bool> generalImprovementsActive)
        {
            ResetOwnership();
            ClockOwnership.RegisterKnownOwners(generalImprovementsActive);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
        }

        private static ClockFrame AtMinutes(float minutes)
        {
            return ClockViewModel.Sample(minutes / EighteenHourDayMinutes, 18f, true, false, true);
        }

        private static bool Nearly(float actual, float expected) => Math.Abs(actual - expected) < 0.0001f;

        private static void ResetOwnership()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }
    }
}
