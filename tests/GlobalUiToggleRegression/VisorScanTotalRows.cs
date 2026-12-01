using System;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The scan's total on the visor's pickup line, second round: the item count latched to the game's total text
    /// (<see cref="VisorScanCount"/>) and the held total's way with the warning line's notices
    /// (<see cref="VisorPickupLine.NoticeShowing"/>). Times are seconds; a held entry fades in over 0.12 s and rises 8.13 px
    /// to its place, and a pickup runs 3.4 s from its cue.
    /// </summary>
    internal static class VisorScanTotalRows
    {
        private const float Coarse = 1e-3f;
        private const float Fade = 0.01f; // an alpha read between two frames of the rig

        internal static void Run(Action<bool, string> assert)
        {
            CountLatched(assert);
            CountReset(assert);
            NoticeHidesTotal(assert);
            PickupAndNotice(assert);
            NoticeGoesAway(assert);
            NoticeLineAndTotal(assert);
        }

        // VS-T7: the count is read when the game's total text changes and kept while it stands still.
        private static void CountLatched(Action<bool, string> assert)
        {
            var count = new VisorScanCount();

            // The count-up: each step of the text reads the nodes held at that moment.
            bool countUp = count.Latch("$20", true, 3) == 3 && count.Latch("$300", true, 7) == 7 && count.Latch("$640", true, 9) == 9;

            // A grab: the game's text stands at $640, the scan holds 8 nodes now, the line keeps 9 beside it.
            bool grab = count.Latch("$640", true, 8) == 9 && count.Latch("$640", true, 8) == 9 && count.Latch("$640", true, 7) == 9;

            // The text changes: the count is read again.
            bool reread = count.Latch("$700", true, 8) == 8 && count.Latch("$700", true, 6) == 8;

            // Another text object with the same characters is the same text.
            bool value = count.Latch(new string(new[] { '$', '7', '0', '0' }), true, 5) == 8;
            assert(countUp && grab && reread && value,
                "VS-T7: the count beside the total must be read each time the game's total text changes and stay while the text stands still, so a grab that leaves the text at $640 keeps 9 items (count-up "
                + countUp + ", grab " + grab + ", reread " + reread + ", same characters " + value + ").");
        }

        // VS-T8: a scan that ends or a total released forgets the count, even when the text comes back the same.
        private static void CountReset(Action<bool, string> assert)
        {
            var count = new VisorScanCount();
            count.Latch("$640", true, 9);

            // The total is hidden; the game's text object keeps its last text.
            bool hidden = count.Latch("$640", false, 0) == 0;
            bool again = count.Latch("$640", true, 7) == 7 && count.Latch("$640", true, 5) == 7;

            // Hidden between two different counts under one text: the second ping reads its own nodes.
            count.Latch("$640", false, 0);
            bool second = count.Latch("$640", true, 4) == 4;
            assert(hidden && again && second,
                "VS-T8: a total that was not shown must be forgotten, so the same text coming back reads the count again (hidden " + hidden + ", again " + again + ", second " + second + ").");
        }

        // VS-T9: a notice takes the held total off the line at once; it comes back after the notice as after a pickup.
        private static void NoticeHidesTotal(Action<bool, string> assert)
        {
            string words = VisorScanTable.TotalWords(9);
            var line = new VisorPickupLine();
            line.Hold("$1006", words, 1f);
            bool shown = line.Shows && Near(line.Alpha(2f), 1f, Coarse);

            line.NoticeShowing(true, 3f);
            bool hidden = line.Active && !line.Shows && line.Alpha(3f) == 0f && line.Alpha(5f) == 0f && line.Alpha(30f) == 0f
                && !line.Done(30f) && line.Value == "$1006" && line.Name == words;

            // A hold while the notice shows only takes the texts.
            line.Hold("$1100", VisorScanTable.TotalWords(10), 6f);
            bool texts = line.Alpha(6.5f) == 0f && line.Value == "$1100" && line.Name == VisorScanTable.TotalWords(10);

            line.NoticeShowing(false, 10f);
            bool back = line.Shows && Near(line.Alpha(10f), 0f, Coarse) && Near(line.Alpha(10.06f), 0.5f, Fade) && Near(line.Alpha(10.12f), 1f, Fade)
                && Near(line.Rise(10f), 8.13f, Fade) && Near(line.Rise(10.3f), 0f, Coarse) && !line.Done(30f);

            // A total held while a notice shows waits the same way.
            var late = new VisorPickupLine();
            late.NoticeShowing(true, 1f);
            late.Hold("$1006", words, 2f);
            bool waits = late.Active && !late.Shows && late.Alpha(2.5f) == 0f && !late.Done(2.5f);
            late.NoticeShowing(false, 5f);
            bool arrives = Near(late.Alpha(5.06f), 0.5f, Fade) && Near(late.Alpha(5.12f), 1f, Fade) && Near(late.Rise(5f), 8.13f, Fade);
            assert(shown && hidden && texts && back && waits && arrives,
                "VS-T9: while the notice line shows a notice the held total must draw nothing (and stay held, texts taken), and when the notice ends fade in over 0.12 s and rise 8.13 px as after a pickup (shown "
                + shown + ", hidden " + hidden + ", texts " + texts + ", back " + back + ", waits " + waits + ", arrives " + arrives + ").");
        }

        // VS-T10: a pickup shows over a notice, and a notice that starts during a pickup does not drop the held total.
        private static void PickupAndNotice(Action<bool, string> assert)
        {
            string words = VisorScanTable.TotalWords(9);
            var line = new VisorPickupLine();
            line.Hold("$1006", words, 1f);
            line.NoticeShowing(true, 2f);
            line.Show("Value: $42", "Large axle collected!", 4f);
            bool pickup = line.Shows && line.Value == "+42" && Near(line.Alpha(4.06f), 0.5f, Fade) && Near(line.Alpha(6f), 1f, Coarse) && !line.Done(7.39f);

            // The pickup ends at 7.4 s with the notice still up: the total stays held and hidden.
            bool hidden = line.Alpha(7.5f) == 0f && line.Active && !line.Done(30f) && !line.Shows && line.Alpha(30f) == 0f;
            line.NoticeShowing(false, 9f);
            bool returns = line.Shows && line.Value == "$1006" && line.Name == words && Near(line.Alpha(9.06f), 0.5f, Fade) && Near(line.Alpha(9.12f), 1f, Fade);

            // A notice that starts and ends inside a pickup changes nothing: the total fades in from the pickup's end.
            var inside = new VisorPickupLine();
            inside.Hold("$1006", words, 1f);
            inside.Show("Value: $42", "Large axle collected!", 4f);
            inside.NoticeShowing(true, 5f);
            bool covered = Near(inside.Alpha(5.5f), 1f, Coarse) && inside.Value == "+42";
            inside.NoticeShowing(false, 6f);
            bool kept = Near(inside.Alpha(6.5f), 1f, Coarse) && inside.Value == "+42" && Near(inside.Alpha(7.46f), 0.5f, Fade)
                && inside.Value == "$1006" && Near(inside.Alpha(7.6f), 1f, Fade) && !inside.Done(30f);
            assert(pickup && hidden && returns && covered && kept,
                "VS-T10: a pickup must show whether or not a notice does, and a notice that starts during a pickup must leave the held total held, hidden until the notice ends, then fade in (pickup "
                + pickup + ", hidden " + hidden + ", returns " + returns + ", covered " + covered + ", kept " + kept + ").");
        }

        // VS-T11: the notice is stated each time it is used, so a notice surface that went away (hand-back, theme change)
        // releases the block with its next statement; a total released meanwhile does not come back.
        private static void NoticeGoesAway(Action<bool, string> assert)
        {
            string words = VisorScanTable.TotalWords(9);
            var line = new VisorPickupLine();
            line.Hold("$1006", words, 1f);
            line.NoticeShowing(true, 2f);
            line.NoticeShowing(true, 3f);
            bool blocked = line.Alpha(3f) == 0f && !line.Shows;

            // The surface is gone: its reader states no notice.
            line.NoticeShowing(false, 4f);
            bool freed = line.Shows && Near(line.Alpha(4.12f), 1f, Fade);

            // Released by the scan while the notice shows: nothing returns when the notice ends.
            var released = new VisorPickupLine();
            released.Hold("$1006", words, 1f);
            released.NoticeShowing(true, 2f);
            released.Release(3f);
            released.NoticeShowing(false, 3.1f);
            bool gone = !released.Active && released.Alpha(3.1f) == 0f && released.Done(3.1f);

            // Handed back at once while the notice shows.
            var handed = new VisorPickupLine();
            handed.Hold("$1006", words, 1f);
            handed.NoticeShowing(true, 2f);
            handed.ReleaseNow();
            handed.NoticeShowing(false, 3f);
            bool handedBack = !handed.Active && handed.Alpha(3f) == 0f && handed.Done(3f);
            assert(blocked && freed && gone && handedBack,
                "VS-T11: a notice surface that is gone must release the block with the next statement, and a total released or handed back while the notice showed must not return after it (blocked "
                + blocked + ", freed " + freed + ", released " + gone + ", handed back " + handedBack + ").");
        }

        // VS-T12: with the real notice line feeding the block as the renderer does, a notice and the total are never drawn
        // together and the total is back once the notice has ended.
        private static void NoticeLineAndTotal(Action<bool, string> assert)
        {
            const float Step = 0.05f;
            float time = 0f;
            var queue = new NotificationQueue(NotificationDurations.Vanilla, () => time);
            var notice = new VisorNoticeLine(text => text.Length * 10f);
            var line = new VisorPickupLine();
            line.Hold("$640", VisorScanTable.TotalWords(9), 0f);

            bool before = false;
            bool noticeSeen = false;
            bool together = false;
            bool hiddenWhile = true;
            float lastActive = -1f;
            float noticeStart = -1f;
            for (int tick = 1; tick <= 400; tick++)
            {
                time = tick * Step;
                if (tick == 20)
                {
                    before = Near(line.Alpha(time), 1f, Coarse) && line.Shows;
                    queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip", "body");
                }

                queue.Tick();
                for (int lane = 0; lane < NotificationQueue.LaneCount; lane++)
                {
                    int count = queue.VisibleCount((NotificationLane)lane);
                    for (int index = 0; index < NotificationQueue.VisiblePerLane; index++)
                        notice.Set((NotificationLane)lane, index, index < count ? queue.GetVisible((NotificationLane)lane, index) : null);
                }

                notice.Step(time);
                line.NoticeShowing(notice.Active, time);
                float noticeAlpha = notice.Alpha(time);
                float totalAlpha = line.Alpha(time);
                if (notice.Active)
                {
                    noticeSeen = true;
                    lastActive = time;
                    if (noticeStart < 0f)
                        noticeStart = time;
                    hiddenWhile &= totalAlpha == 0f && !line.Shows;
                }

                together |= noticeAlpha > 0f && totalAlpha > 0f;
            }

            bool back = noticeSeen && Near(line.Alpha(time), 1f, Coarse) && line.Shows && !line.Done(time);
            assert(before && noticeSeen && hiddenWhile && !together && back,
                "VS-T12: with the notice line's own state feeding the pickup line, the held total must draw nothing from the first frame of a notice to its last, never draw together with it, and be back at full alpha afterwards (before "
                + before + ", notice seen " + noticeSeen + " from " + noticeStart.ToString("0.00") + " to " + lastActive.ToString("0.00") + ", hidden while " + hiddenWhile + ", together " + together + ", back " + back + ").");
        }

        private static bool Near(float actual, float expected, float tolerance) => Math.Abs(actual - expected) <= tolerance;
    }
}
