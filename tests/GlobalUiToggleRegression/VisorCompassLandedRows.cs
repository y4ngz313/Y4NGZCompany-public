using System;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive frame compass's landed rule (<see cref="VisorFrameCompassModel"/>): the strip shows only once the ship
    /// has landed and Compass Visibility is not Hidden, at the compass alpha whatever the clock's alpha is; the clock text and
    /// icon keep the clock's own alpha; the ink and light box holds only what draws. Each frame is replayed as the frame
    /// clock's attachment applies it: the root at the group alpha and each part's group at its share of it.
    /// </summary>
    internal static class VisorCompassLandedRows
    {
        private const double Tolerance = 1e-4;

        internal static void Run(Action<bool, string> assert)
        {
            OrbitHidesTheStrip(assert);
            LoadingAndDescentHideTheStrip(assert);
            LandedShowsTheStripBesideTheClock(assert);
            LandedStripOutlivesTheGamesClockHide(assert);
            TakeOffHidesTheStrip(assert);
            HiddenSettingHidesTheLandedStrip(assert);
            ClockKeepsItsOwnAlpha(assert);
            BoxHoldsOnlyWhatDraws(assert);
        }

        // VF-COMPASS-LAND-ORBIT. Mutant: StripShown ignoring landed (`!hidesCompass`, the strip whenever the setting allows)
        // draws the strip in orbit.
        private static void OrbitHidesTheStrip(Action<bool, string> assert)
        {
            Frame orbit = Draw(false, false, true, false, false, 0f, 1f);
            assert(!orbit.Landed && orbit.Strip == 0f && orbit.Clock == 0f && orbit.Group == 0f,
                $"VF-COMPASS-LAND-ORBIT: in orbit (doors off, ship phase) nothing draws: the strip, the clock and the group at 0 (got landed {orbit.Landed}, strip {orbit.Strip}, clock {orbit.Clock}, group {orbit.Group}).");
        }

        // VF-COMPASS-LAND-LOAD. Mutant: Landed without the doors (`!shipLeaving && !inShipPhase`) shows the strip from the
        // start of the descent, over the loading screen.
        private static void LoadingAndDescentHideTheStrip(Action<bool, string> assert)
        {
            Frame load = Draw(false, false, false, false, false, 0f, 1f);
            assert(!load.Landed && load.Strip == 0f && load.Group == 0f,
                $"VF-COMPASS-LAND-LOAD: during the loading screen and the descent (ship phase over, doors not yet enabled) the strip does not draw (got landed {load.Landed}, strip {load.Strip}, group {load.Group}).");
        }

        // VF-COMPASS-LAND-CLOCK. Mutants: StripAlpha ignoring the compass alpha (`stripShown ? 1f : 0f`) loses HUD opacity and
        // the idle fade on the strip; GroupAlpha returning the strip's alpha alone gives the clock a share above 1.
        private static void LandedShowsTheStripBesideTheClock(Action<bool, string> assert)
        {
            Frame moon = Draw(true, false, false, false, true, 0.7f, 0.4f);
            Frame company = Draw(true, false, false, false, false, 0f, 0.4f);
            assert(moon.Landed && Near(moon.Strip, 0.4) && Near(moon.Clock, 0.7) && moon.SharesValid
                    && company.Landed && Near(company.Strip, 0.4) && company.Clock == 0f && company.SharesValid,
                $"VF-COMPASS-LAND-CLOCK: landed (doors on, not leaving, ship phase over) the strip draws at the compass alpha 0.4 beside a clock at 0.7, each part's share within 0..1 (got strip {moon.Strip}, clock {moon.Clock}, shares {moon.StripShare}/{moon.ClockShare}); at the Company, where the animator never shows the clock, the strip alone (got strip {company.Strip}, clock {company.Clock}).");
        }

        // VF-COMPASS-LAND-HIDDEN-CLOCK. Mutant: GroupAlpha following the clock's alpha while the clock is visible
        // (`clockVisible ? clockAlpha : stripAlpha`) hides the strip with the clock in the ship and the facility.
        private static void LandedStripOutlivesTheGamesClockHide(Action<bool, string> assert)
        {
            Frame full = Draw(true, false, false, false, true, 0f, 1f);
            Frame faded = Draw(true, false, false, false, true, 0f, 0.6f);
            assert(Near(full.Strip, 1.0) && full.Clock == 0f && Near(faded.Strip, 0.6) && faded.Clock == 0f && full.SharesValid,
                $"VF-COMPASS-LAND-HIDDEN-CLOCK: landed, with the animator showing the clock and the game hiding it (clock alpha 0), the strip draws at the compass alpha (1 gives {full.Strip}, 0.6 gives {faded.Strip}) and the clock does not ({full.Clock}, {faded.Clock}).");
        }

        // VF-COMPASS-LAND-TAKEOFF. Mutant: Landed without the leaving flag (`doorsEnabled && !inShipPhase`) keeps the strip
        // from the lever pull until the doors close at the round's end.
        private static void TakeOffHidesTheStrip(Action<bool, string> assert)
        {
            Frame lever = Draw(true, true, false, false, true, 0.7f, 1f);
            Frame left = Draw(false, true, false, false, false, 0f, 1f);
            assert(!lever.Landed && lever.Strip == 0f && Near(lever.Clock, 0.7) && !left.Landed && left.Strip == 0f,
                $"VF-COMPASS-LAND-TAKEOFF: from the lever pull (doors on, leaving) and after the doors close the strip does not draw while the clock keeps its 0.7 (got landed {lever.Landed}/{left.Landed}, strip {lever.Strip}/{left.Strip}, clock {lever.Clock}).");
        }

        // VF-COMPASS-LAND-SETTING. Mutant: StripShown ignoring Compass Visibility (`landed`) draws a Hidden strip once landed.
        private static void HiddenSettingHidesTheLandedStrip(Action<bool, string> assert)
        {
            Frame hidden = Draw(true, false, false, true, true, 0.7f, 1f);
            assert(hidden.Landed && hidden.Strip == 0f && Near(hidden.Clock, 0.7) && hidden.SharesValid,
                $"VF-COMPASS-LAND-SETTING: landed with Compass Visibility Hidden the strip does not draw and the clock keeps its 0.7 (got strip {hidden.Strip}, clock {hidden.Clock}).");
        }

        // VF-COMPASS-LAND-CLOCK-ALPHA. Mutants: ClockAlpha ignoring the animator (`clockAlpha`) draws the clock while it is not
        // visible; Share returning the part's own alpha (`alpha`) multiplies it by the group's, so HUD opacity applies twice.
        private static void ClockKeepsItsOwnAlpha(Action<bool, string> assert)
        {
            float shown = VisorFrameCompassModel.ClockAlpha(true, 0.7f);
            float hiddenByGame = VisorFrameCompassModel.ClockAlpha(true, 0f);
            float notVisible = VisorFrameCompassModel.ClockAlpha(false, 1f);
            // HUD opacity 0.5: the clock's 0.7 arrives as 0.35 and the frame's 1 as 0.5, each with the opacity on once.
            Frame dimmed = Draw(true, false, false, false, true, 0.35f, 0.5f);
            assert(Near(shown, 0.7) && hiddenByGame == 0f && notVisible == 0f && Near(dimmed.Clock, 0.35) && Near(dimmed.Strip, 0.5),
                $"VF-COMPASS-LAND-CLOCK-ALPHA: the clock text and icon take the clock alpha while the animator shows the clock (0.7 gives {shown}, 0 gives {hiddenByGame}) and 0 while it does not (got {notVisible}); at HUD opacity 0.5 the clock draws at 0.35 and the strip at 0.5 (got {dimmed.Clock}, {dimmed.Strip}).");
        }

        // VF-COMPASS-LAND-BOX. Mutants: the union while only the clock shows (the strip's box read and joined whatever
        // stripShows is: ink and light over a hidden strip); a box while neither shows (`return stripShows || clockShows` ->
        // `true`: ink and light over empty glass in orbit).
        private static void BoxHoldsOnlyWhatDraws(Action<bool, string> assert)
        {
            VisorFrameClock clock = VisorFrameLayout.PlaceClock(60f);
            VisorFrameCompassModel.Bounds(0f, out float sl, out float st, out float sr, out float sb);
            VisorFrameCompassModel.ClockBounds(clock, 0f, out float kl, out float kt, out float kr, out float kb);

            bool none = VisorFrameCompassModel.DrawnBounds(false, false, clock, 0f, out float nl, out float nt, out float nr, out float nb);
            bool strip = VisorFrameCompassModel.DrawnBounds(true, false, clock, 0f, out float pl, out float pt, out float pr, out float pb);
            bool clockOnly = VisorFrameCompassModel.DrawnBounds(false, true, clock, 0f, out float cl, out float ct, out float cr, out float cb);
            bool both = VisorFrameCompassModel.DrawnBounds(true, true, clock, 0f, out float ul, out float ut, out float ur, out float ub);

            bool empty = !none && nl == 0f && nt == 0f && nr == 0f && nb == 0f;
            bool stripBox = strip && pl == sl && pt == st && pr == sr && pb == sb;
            bool clockBox = clockOnly && cl == kl && ct == kt && cr == kr && cb == kb;
            bool union = both && ul == Math.Min(sl, kl) && ut == Math.Min(st, kt) && ur == Math.Max(sr, kr) && ub == Math.Max(sb, kb);
            bool wider = sl < kl; // the strip reaches further left than the clock, so the two boxes differ
            assert(empty && stripBox && clockBox && union && wider,
                $"VF-COMPASS-LAND-BOX: the box is none while neither part shows ({empty}), the strip's alone while only the strip shows ({stripBox}), the clock's alone while only the clock shows ({clockBox}, strip left {sl} vs clock left {kl}) and their union while both do ({union}).");
        }

        // One frame as the attachment draws it: landed from the round's three flags, the strip's and the clock's alphas, the
        // root at the group alpha and each part's group at its share, so what reaches the glass is the group times the share.
        private static Frame Draw(bool doors, bool leaving, bool inShipPhase, bool hidesCompass, bool clockVisible, float clockAlpha,
            float compassAlpha)
        {
            bool landed = VisorFrameCompassModel.Landed(doors, leaving, inShipPhase);
            float strip = VisorFrameCompassModel.StripAlpha(VisorFrameCompassModel.StripShown(landed, hidesCompass), compassAlpha);
            float clock = VisorFrameCompassModel.ClockAlpha(clockVisible, clockAlpha);
            float group = VisorFrameCompassModel.GroupAlpha(clockVisible, clockAlpha, strip);
            float stripShare = VisorFrameCompassModel.Share(strip, group);
            float clockShare = VisorFrameCompassModel.Share(clock, group);
            return new Frame
            {
                Landed = landed,
                Group = group,
                StripShare = stripShare,
                ClockShare = clockShare,
                Strip = group * stripShare,
                Clock = group * clockShare,
            };
        }

        private static bool Near(double actual, double expected) => Math.Abs(actual - expected) <= Tolerance;

        private struct Frame
        {
            internal bool Landed;
            internal float Group;
            internal float StripShare;
            internal float ClockShare;
            internal float Strip;
            internal float Clock;

            // A CanvasGroup's alpha runs 0..1, so a share outside it cannot draw the part at its alpha.
            internal bool SharesValid => StripShare >= 0f && StripShare <= 1f && ClockShare >= 0f && ClockShare <= 1f;
        }
    }
}
