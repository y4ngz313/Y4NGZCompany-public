using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (H2): the Notifications theme rules off-engine. The real queue feeds
    /// <see cref="NotificationLaneCues"/> in the renderer's paint order (Begin, then per visible card
    /// Step, the returned cue lengths and Alpha), so the rows prove which cue plays when and how long
    /// each card fades; the header-line row runs the themed text rule on what the real intake queues.
    /// The slot rows run the real ownership gate and Core's theme slot against a recording package
    /// shaped like <c>HairlineThemePackage</c>, which stands in for the Unity-bound Hairline renderer.
    /// </summary>
    internal static class HairlineNotificationRows
    {
        private const float Frame = 1f / 60f;
        private const float Tolerance = 0.001f;

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                ShowPlaysOncePerNewEntry(assert);
                HidePlaysOnceWhenTheFadeOutStarts(assert);
                WarningFollowsShowOnAlertTiersOnly(assert);
                ThemeLengthsReplaceTheConstantFades(assert);
                VanillaAndUnownedNeverBindOrCue(assert);
                ThemeArrivingMidDisplayReplaysNothing(assert);
                AnnouncementLineLeadsWithItsLabel(assert);
                NotificationPrefabRows.Run(assert);
            }
            finally
            {
                Reset();
                // Later rows publish Hairline: restore the suite's stub package.
                TestThemePackages.InstallCustomThemes();
            }
        }

        private static void ShowPlaysOncePerNewEntry(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = NewQueue(clock);
            var tips = ThemedLane(queue, NotificationLane.Tip, 0.2f, 0.25f);

            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Alpha", "First");
            long first = queue.GetVisible(NotificationLane.Tip, 0).Sequence;
            tips.PaintUntil(clock, 1f, true);
            assert(tips.Count(HudMotionCue.Show) == 1 && tips.Count(HudMotionCue.Show, first) == 1 && tips.Log[0].At == 0f,
                "H2-N1: a themed tip must play Show once, at its first paint, and never again on the frames it stays shown.");

            float arrived = clock.Now;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Bravo", "Second");
            long second = queue.GetVisible(NotificationLane.Tip, 0).Sequence;
            tips.PaintUntil(clock, 1.5f, true);
            // Within the dedupe window: the same entry refreshed, no new card.
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Alpha", "First");
            tips.PaintUntil(clock, 3f, true);
            assert(second != first && tips.Count(HudMotionCue.Show) == 2 && tips.Count(HudMotionCue.Show, first) == 1
                && tips.Count(HudMotionCue.Show, second) == 1 && tips.FirstAt(HudMotionCue.Show, second) == arrived,
                "H2-N1: a new tip must play Show once when it arrives; the older card it shifts down and a dedupe repost must not play Show again.");
        }

        private static void HidePlaysOnceWhenTheFadeOutStarts(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = NewQueue(clock);
            var tips = ThemedLane(queue, NotificationLane.Tip, 0.2f, 0.25f);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Alpha", "Fades");
            float expires = queue.GetVisible(NotificationLane.Tip, 0).ExpiresAt;
            tips.PaintUntil(clock, expires + 0.5f, true);
            float hideAt = tips.FirstAt(HudMotionCue.Hide, -1);
            float fadeStart = expires - NotificationThemeRules.FadeOutSeconds;
            assert(tips.Count(HudMotionCue.Hide) == 1 && hideAt > fadeStart && hideAt <= fadeStart + Frame + Tolerance
                && queue.VisibleCount(NotificationLane.Tip) == 0,
                "H2-N2: a themed tip must play Hide once, on the first frame of its last 0.25 s, and not on every fading frame.");

            clock.Now = 0f;
            queue = NewQueue(clock);
            var status = ThemedLane(queue, NotificationLane.Status, 0.2f, 0f);
            // Vanilla rewrites the status text every frame while the condition holds.
            while (clock.Now < 1f)
            {
                queue.PostStatus("Drowning");
                status.Paint(true);
                clock.Now += Frame;
            }
            float lastPost = clock.Now - Frame;
            status.PaintUntil(clock, 3.5f, true);
            float firstHide = status.FirstAt(HudMotionCue.Hide, -1);
            assert(status.Count(HudMotionCue.Hide) == 1 && firstHide > lastPost + NotificationThemeRules.StatusHoldSeconds
                && firstHide <= lastPost + NotificationThemeRules.StatusHoldSeconds + Frame + Tolerance,
                "H2-N2: a themed status card must play Hide once, when its 2.2 s hold after the last refresh ends, not while vanilla keeps refreshing it.");

            // The condition comes back mid-fade: the same card holds again, then fades again.
            queue.PostStatus("Drowning");
            status.PaintUntil(clock, 10f, true);
            assert(status.Count(HudMotionCue.Show) == 1 && status.Count(HudMotionCue.Hide) == 2,
                "H2-N2: a refresh that ends a status card's fade must re-arm Hide for its next fade-out, without a second Show.");
        }

        private static void WarningFollowsShowOnAlertTiersOnly(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = NewQueue(clock);
            var tips = ThemedLane(queue, NotificationLane.Tip, 0.2f, 0.25f);
            var global = ThemedLane(queue, NotificationLane.Global, 0.2f, 0.25f);
            var status = ThemedLane(queue, NotificationLane.Status, 0.2f, 0f);

            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Hint", "Ordinary");
            queue.Post(NotificationLane.Global, NotificationTier.Global, null, "The ship leaves in 30 minutes");
            for (int frame = 0; frame < 30; frame++)
            {
                tips.Paint(true);
                global.Paint(true);
                status.Paint(true);
                clock.Now += Frame;
            }
            assert(tips.Count(HudMotionCue.Show) == 1 && global.Count(HudMotionCue.Show) == 1
                && tips.Count(HudMotionCue.Warning) == 0 && global.Count(HudMotionCue.Warning) == 0,
                "H2-N3: an Info tip and a Global announcement must play Show but never Warning.");

            queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Hazard", "Warning tier");
            long warning = queue.GetVisible(NotificationLane.Tip, 0).Sequence;
            queue.PostStatus("Drowning");
            long danger = queue.GetVisible(NotificationLane.Status, 0).Sequence;
            float posted = clock.Now;
            while (clock.Now < 8f)
            {
                tips.Paint(true);
                global.Paint(true);
                status.Paint(true);
                clock.Now += Frame;
            }
            assert(tips.Count(HudMotionCue.Warning) == 1 && tips.Count(HudMotionCue.Warning, warning) == 1
                && status.Count(HudMotionCue.Warning) == 1 && status.Count(HudMotionCue.Warning, danger) == 1
                && global.Count(HudMotionCue.Warning) == 0,
                "H2-N3: a Warning tier tip and a Danger status card must each play Warning exactly once; the Global lane never.");
            assert(tips.WarningsFollowTheirShow() && status.WarningsFollowTheirShow()
                && Near(tips.FirstAt(HudMotionCue.Warning, warning), posted) && Near(status.FirstAt(HudMotionCue.Warning, danger), posted),
                "H2-N3: Warning must play right after the same card's Show, in the paint the entry first shows, never on its own later.");
        }

        private static void ThemeLengthsReplaceTheConstantFades(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = NewQueue(clock);
            var tips = new LanePainter(queue, NotificationLane.Tip, 0.2f, 0.2f);
            var global = new LanePainter(queue, NotificationLane.Global, 0.2f, 0.2f);
            var status = new LanePainter(queue, NotificationLane.Status, 0.2f, 0.2f);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Alpha", "Unthemed");
            queue.Post(NotificationLane.Global, NotificationTier.Global, null, "Unthemed announcement");
            queue.PostStatus("Drowning");
            float tipExpires = queue.GetVisible(NotificationLane.Tip, 0).ExpiresAt;
            float globalExpires = queue.GetVisible(NotificationLane.Global, 0).ExpiresAt;
            float statusHoldEnd = queue.GetVisible(NotificationLane.Status, 0).LastPostAt + NotificationThemeRules.StatusHoldSeconds;
            float statusExpires = queue.GetVisible(NotificationLane.Status, 0).ExpiresAt;

            // In time order: every paint ticks the queue, which expires the status card at 4.52 s.
            bool fadeIn = AlphaAt(clock, tips, 0.06f, false, 0.5f) && AlphaAt(clock, global, 0.06f, false, 0.5f)
                && AlphaAt(clock, status, 0.06f, false, 1f) && AlphaAt(clock, tips, 0.12f, false, 1f);
            bool fadeOut = AlphaAt(clock, status, statusHoldEnd, false, 1f)
                && AlphaAt(clock, status, (statusHoldEnd + statusExpires) * 0.5f, false, 0.5f)
                && AlphaAt(clock, global, globalExpires - 0.2f, false, 0.8f)
                && AlphaAt(clock, tips, tipExpires - 0.125f, false, 0.5f);
            assert(fadeIn && fadeOut && tips.Log.Count == 0 && global.Log.Count == 0 && status.Log.Count == 0,
                "H2-N4: unthemed cards must play no cue and keep the consumer's fades exactly: tips and announcements in over 0.12 s and out over their last 0.25 s, status held 2.2 s then faded to expiry.");

            clock.Now = 0f;
            queue = NewQueue(clock);
            tips = ThemedLane(queue, NotificationLane.Tip, 0.2f, 0.2f);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Alpha", "Themed");
            tipExpires = queue.GetVisible(NotificationLane.Tip, 0).ExpiresAt;
            bool themedIn = AlphaAt(clock, tips, 0f, true, 0f) && AlphaAt(clock, tips, 0.1f, true, 0.5f)
                && AlphaAt(clock, tips, 0.2f, true, 1f);
            bool themedOut = AlphaAt(clock, tips, tipExpires - 0.24f, true, 1f) && AlphaAt(clock, tips, tipExpires - 0.1f, true, 0.5f);
            assert(themedIn && themedOut && tips.Count(HudMotionCue.Show) == 1 && tips.Count(HudMotionCue.Hide) == 1,
                "H2-N4: a themed card must fade in and out over the seconds its Show and Hide returned (0.2 s here), not 0.12 s and 0.25 s.");

            clock.Now = 0f;
            queue = NewQueue(clock);
            tips = ThemedLane(queue, NotificationLane.Tip, 0f, 0f);
            status = ThemedLane(queue, NotificationLane.Status, 0.2f, 0f);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Alpha", "No theme motion");
            queue.PostStatus("Drowning");
            tipExpires = queue.GetVisible(NotificationLane.Tip, 0).ExpiresAt;
            statusHoldEnd = queue.GetVisible(NotificationLane.Status, 0).LastPostAt + NotificationThemeRules.StatusHoldSeconds;
            statusExpires = queue.GetVisible(NotificationLane.Status, 0).ExpiresAt;
            bool kept = AlphaAt(clock, tips, 0f, true, 0f) && AlphaAt(clock, tips, 0.06f, true, 0.5f)
                && AlphaAt(clock, status, statusHoldEnd, true, 1f)
                && AlphaAt(clock, status, (statusHoldEnd + statusExpires) * 0.5f, true, 0.5f)
                && AlphaAt(clock, tips, tipExpires - 0.125f, true, 0.5f);
            assert(kept && tips.Count(HudMotionCue.Show) == 1 && tips.Count(HudMotionCue.Hide) == 1 && status.Count(HudMotionCue.Hide) == 1,
                "H2-N4: a cue the theme returns 0 for must leave that fade on the consumer's constants (a status card keeps its hold-then-fade).");
        }

        private static void VanillaAndUnownedNeverBindOrCue(Action<bool, string> assert)
        {
            Reset();
            var journal = new AttachJournal();
            HudThemePackages.Register(new NotificationsPackage(journal));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
            assert(StatusTextCoverageGate.NotificationQueueActive && HudThemePackages.RendererFor(HudSurface.Notifications) != null,
                "H2-N5: precondition: under Hairline Y4NGZUI must own Notifications and the package must render it.");

            // The renderer's binding: the Changed handler is its only re-resolve, and each LateUpdate
            // hands it the live ownership gate.
            var binding = new NotificationThemeBinding(HudSurface.Notifications);
            HudSurfaceSlot slot = binding.Slot;
            HudThemePackages.Changed += binding.SyncIfBound;
            var root = new Transform();

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            HudSurfaceOwnership.Resolve();
            bool owned = StatusTextCoverageGate.NotificationQueueActive;
            var clock = new Clock();
            NotificationQueue queue = NewQueue(clock);
            var tips = new LanePainter(queue, NotificationLane.Tip, 0.2f, 0.25f);
            var status = new LanePainter(queue, NotificationLane.Status, 0.2f, 0f);
            queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Hazard", "Under Vanilla");
            queue.PostStatus("Drowning");
            while (clock.Now < 8f)
            {
                binding.Set(StatusTextCoverageGate.NotificationQueueActive, root);
                tips.Paint(slot.IsThemed);
                status.Paint(slot.IsThemed);
                clock.Now += Frame;
            }
            assert(!owned && !binding.Bound && (object)slot.Root == null && !slot.IsThemed && journal.Attaches == 0
                && tips.Log.Count == 0 && status.Log.Count == 0,
                "H2-N5: under Vanilla the Notifications slot must never bind, no renderer may attach and no card may play a cue.");

            HudSurfaceOwnership.ModeProvider = surface =>
                surface == HudSurface.Notifications ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
            Frames(binding, root, 10);
            assert(!StatusTextCoverageGate.NotificationQueueActive && HudThemePackages.RendererFor(HudSurface.Notifications) != null
                && !binding.Bound && (object)slot.Root == null && journal.Attaches == 0,
                "H2-N5: with Hairline active but Notifications handed to stock, the slot must stay unbound so the Hairline renderer never attaches.");

            HudSurfaceOwnership.ModeProvider = null;
            HudSurfaceOwnership.Resolve();
            Frames(binding, root, 10);
            var first = slot.Attachment as RecordingAttachment;
            assert(binding.Bound && first != null && ReferenceEquals(first.Root, root) && journal.Attaches == 1,
                "H2-N5: on the owned edge under Hairline the slot must bind the renderer's root and attach once across the owned frames.");

            HudSurfaceOwnership.ModeProvider = surface =>
                surface == HudSurface.Notifications ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            Frames(binding, root, 10);
            assert(!binding.Bound && first != null && first.Disposals == 1 && journal.Live == 0 && !slot.IsThemed
                && (object)slot.Root == null && journal.Attaches == 1,
                "H2-N5: losing Notifications must unbind once, disposing the attachment once across the unowned frames, so the stock hand-back finds no theme on the cards.");

            HudSurfaceOwnership.ModeProvider = null;
            HudSurfaceOwnership.Resolve();
            Frames(binding, root, 10);
            var second = slot.Attachment as RecordingAttachment;
            assert(second != null && first != null && !ReferenceEquals(second, first) && journal.Attaches == 2 && first.Disposals == 1,
                "H2-N5: regaining Notifications must bind again on that edge with one new attachment.");

            // The slot lets go of a destroyed root on the next Changed; owned frames after it are not
            // edges, so they must not bind that root again.
            UnityEngine.Object.DestroyImmediate(root);
            binding.SyncIfBound();
            Frames(binding, root, 10);
            assert(binding.Bound && second != null && second.Disposals == 1 && !slot.IsThemed && journal.Attaches == 2,
                "H2-N5: repeated owned frames must not re-bind: a root the slot released stays released until the next ownership edge.");
        }

        // The renderer's LateUpdate, `count` times: the binding hears the live ownership gate each frame.
        private static void Frames(NotificationThemeBinding binding, Transform root, int count)
        {
            for (int frame = 0; frame < count; frame++)
                binding.Set(StatusTextCoverageGate.NotificationQueueActive, root);
        }

        private static void ThemeArrivingMidDisplayReplaysNothing(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = NewQueue(clock);
            var tips = new LanePainter(queue, NotificationLane.Tip, 0.2f, 0.25f);
            queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Hazard", "Already shown");
            tips.PaintUntil(clock, 1f, false);
            tips.PaintUntil(clock, 2f, true);
            assert(tips.Log.Count == 0 && tips.Alpha[0] == 1f,
                "H2-N6: a theme that attaches while a card is already shown must not replay Show or Warning for it.");

            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Fresh", "After the attach");
            tips.PaintUntil(clock, 2.5f, true);
            assert(tips.Count(HudMotionCue.Show) == 1 && tips.Count(HudMotionCue.Warning) == 0,
                "H2-N6: after priming, the next new entry must play Show once.");

            // A new look (another attachment) re-primes: the cards on screen replay nothing again.
            tips.Cues.Reprime();
            tips.PaintUntil(clock, 3f, true);
            // Off and back on (Hairline -> Vanilla -> Hairline) primes once more.
            tips.PaintUntil(clock, 3.5f, false);
            tips.PaintUntil(clock, 4f, true);
            assert(tips.Count(HudMotionCue.Show) == 1 && tips.Count(HudMotionCue.Warning) == 0,
                "H2-N6: a re-attach or a theme switched off and on must not replay Show for cards already on screen.");
        }

        private static void AnnouncementLineLeadsWithItsLabel(Action<bool, string> assert)
        {
            // Vanilla's global announcement as the intake queues it: Global tier, no header.
            var clock = new Clock();
            NotificationQueue queue = NewQueue(clock);
            var intake = new NotificationIntake<string>(queue, new NotificationStockClaims<string>(_ => { }, _ => { }));
            intake.SetOwnership(true, "tip-panel", "global-panel", "status-panel");
            const string text = "The ship leaves in 30 minutes";
            intake.OnGlobal(text);
            NotificationEntry announcement = queue.GetVisible(NotificationLane.Global, 0);
            string line = NotificationThemeRules.HeaderLine(true, NotificationLane.Global, false,
                announcement.Tier, announcement.Header, announcement.Body);
            assert(announcement.Header == null && line == "NOTICE  The ship leaves in 30 minutes",
                "H2-N7: a labelled announcement vanilla wrote without a header must read NOTICE, two spaces, then its text.");

            bool tiers = Labelled(NotificationTier.Info, null, "Body") == "NOTICE  Body"
                && Labelled(NotificationTier.Global, null, "Body") == "NOTICE  Body"
                && Labelled(NotificationTier.Warning, null, "Body") == "WARNING  Body"
                && Labelled(NotificationTier.Danger, null, "Body") == "DANGER  Body";
            assert(tiers,
                "H2-N7: the announcement label must follow the tier: NOTICE for Info and Global, WARNING for Warning, DANGER for Danger.");

            assert(Labelled(NotificationTier.Warning, "Company", "Body") == "Company  Body"
                && Labelled(NotificationTier.Global, null, null) == "NOTICE" && Labelled(NotificationTier.Global, null, string.Empty) == "NOTICE",
                "H2-N7: an entry's own header must replace the tier label, and an announcement with no body must read its label alone.");

            const string header = "Hazard";
            const string body = "Keep away";
            bool verbatim = ReferenceEquals(NotificationThemeRules.HeaderLine(false, NotificationLane.Global, false,
                    announcement.Tier, announcement.Header, announcement.Body), announcement.Body)
                && ReferenceEquals(NotificationThemeRules.HeaderLine(false, NotificationLane.Global, false,
                    NotificationTier.Warning, header, body), header)
                && ReferenceEquals(NotificationThemeRules.HeaderLine(true, NotificationLane.Tip, true,
                    NotificationTier.Warning, header, body), header)
                && ReferenceEquals(NotificationThemeRules.HeaderLine(true, NotificationLane.Tip, false,
                    NotificationTier.Info, null, body), body)
                && ReferenceEquals(NotificationThemeRules.HeaderLine(true, NotificationLane.Status, false,
                    NotificationTier.Danger, header, null), header);
            assert(verbatim,
                "H2-N7: a look that does not label announcements, and every tip or status card, must show the very text vanilla wrote (header, else body on a one-line card).");
        }

        private static string Labelled(NotificationTier tier, string header, string body) =>
            NotificationThemeRules.HeaderLine(true, NotificationLane.Global, false, tier, header, body);

        // A lane the theme attached to before its entries arrive, as in the renderer: the first
        // themed paint primes on an empty lane, so every later entry is new to it.
        private static LanePainter ThemedLane(NotificationQueue queue, NotificationLane lane, float show, float hide)
        {
            var painter = new LanePainter(queue, lane, show, hide);
            painter.Paint(true);
            return painter;
        }

        // Paints the lane once at `at` and compares the card's alpha.
        private static bool AlphaAt(Clock clock, LanePainter lane, float at, bool themed, float expected)
        {
            clock.Now = at;
            lane.Paint(themed);
            return Near(lane.Alpha[0], expected);
        }

        private static bool Near(float actual, float expected) => Math.Abs(actual - expected) <= Tolerance;

        private static NotificationQueue NewQueue(Clock clock) =>
            new NotificationQueue(NotificationDurations.Vanilla, () => clock.Now);

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudThemePackages.ResetForTests();
        }

        private sealed class Clock
        {
            internal float Now;
        }

        private readonly struct Played
        {
            internal Played(float at, HudMotionCue cue, long sequence)
            {
                At = at;
                Cue = cue;
                Sequence = sequence;
            }

            internal float At { get; }
            internal HudMotionCue Cue { get; }
            internal long Sequence { get; }
        }

        /// <summary>
        /// One lane painted the way <c>NotificationRenderer.PaintLane</c> paints it, with a theme that
        /// returns <c>show</c> and <c>hide</c> seconds for its Show and Hide cues. Logs each cue played.
        /// </summary>
        private sealed class LanePainter
        {
            private readonly NotificationQueue _queue;
            private readonly NotificationLane _lane;
            private readonly float _show;
            private readonly float _hide;

            internal LanePainter(NotificationQueue queue, NotificationLane lane, float show, float hide)
            {
                _queue = queue;
                _lane = lane;
                _show = show;
                _hide = hide;
                Cues = new NotificationLaneCues(lane);
            }

            internal NotificationLaneCues Cues { get; }
            internal List<Played> Log { get; } = new List<Played>();
            internal float[] Alpha { get; } = new float[NotificationQueue.VisiblePerLane];

            internal void Paint(bool themed)
            {
                _queue.Tick();
                float now = _queue.Now;
                Cues.Begin(themed);
                int count = _queue.VisibleCount(_lane);
                for (int i = 0; i < count; i++)
                {
                    NotificationEntry entry = _queue.GetVisible(_lane, i);
                    NotificationCardCue cue = Cues.Step(i, entry, now);
                    if ((cue & NotificationCardCue.Show) != 0)
                    {
                        Log.Add(new Played(now, HudMotionCue.Show, entry.Sequence));
                        Cues.SetShowSeconds(i, _show);
                    }
                    if ((cue & NotificationCardCue.Warning) != 0)
                        Log.Add(new Played(now, HudMotionCue.Warning, entry.Sequence));
                    if ((cue & NotificationCardCue.Hide) != 0)
                    {
                        Log.Add(new Played(now, HudMotionCue.Hide, entry.Sequence));
                        Cues.SetHideSeconds(i, _hide);
                    }
                    Alpha[i] = Cues.Alpha(i, entry, now);
                }
            }

            // Frame by frame from the clock's time to `until`.
            internal void PaintUntil(Clock clock, float until, bool themed)
            {
                while (clock.Now < until)
                {
                    Paint(themed);
                    clock.Now += Frame;
                }
            }

            // Cues of a kind played, for one entry or (sequence -1) any.
            internal int Count(HudMotionCue cue, long sequence = -1)
            {
                int count = 0;
                foreach (Played played in Log)
                {
                    if (played.Cue == cue && (sequence < 0 || played.Sequence == sequence))
                        count++;
                }
                return count;
            }

            // When the first such cue played; NaN when it never did.
            internal float FirstAt(HudMotionCue cue, long sequence)
            {
                foreach (Played played in Log)
                {
                    if (played.Cue == cue && (sequence < 0 || played.Sequence == sequence))
                        return played.At;
                }
                return float.NaN;
            }

            // Every Warning comes straight after its own card's Show, in the same paint.
            internal bool WarningsFollowTheirShow()
            {
                for (int i = 0; i < Log.Count; i++)
                {
                    Played played = Log[i];
                    if (played.Cue != HudMotionCue.Warning)
                        continue;
                    if (i == 0)
                        return false;
                    Played before = Log[i - 1];
                    if (before.Cue != HudMotionCue.Show || before.Sequence != played.Sequence || before.At != played.At)
                        return false;
                }
                return true;
            }
        }

        /// <summary>Every attach and dispose across the package's recording attachments.</summary>
        private sealed class AttachJournal
        {
            internal int Attaches { get; private set; }
            internal int Live { get; private set; }

            internal int Attached()
            {
                Attaches++;
                Live++;
                return Attaches;
            }

            internal void Disposed(bool first)
            {
                if (first)
                    Live--;
            }
        }

        /// <summary>Shaped like <c>HairlineThemePackage</c>: one cached renderer for Notifications.</summary>
        private sealed class NotificationsPackage : HudThemePackage
        {
            private readonly HudRendererCache _renderers;

            internal NotificationsPackage(AttachJournal journal)
                : base(HudTheme.Hairline, "Hairline")
            {
                var map = new Dictionary<HudSurface, Func<HudSurfaceRenderer>>
                {
                    { HudSurface.Notifications, () => new RecordingRenderer(journal) },
                };
                _renderers = new HudRendererCache(map);
            }

            public override bool IsAvailable => true;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) => _renderers.Get(surface);
        }

        private sealed class RecordingRenderer : HudSurfaceRenderer
        {
            private readonly AttachJournal _journal;

            internal RecordingRenderer(AttachJournal journal)
            {
                _journal = journal;
            }

            public override HudSurfaceAttachment Attach(Transform root)
            {
                _journal.Attached();
                return new RecordingAttachment(root, _journal);
            }
        }

        private sealed class RecordingAttachment : HudSurfaceAttachment
        {
            private readonly AttachJournal _journal;

            internal RecordingAttachment(Transform root, AttachJournal journal)
            {
                Root = root;
                _journal = journal;
            }

            internal Transform Root { get; }
            internal int Disposals { get; private set; }

            public override void Dispose()
            {
                Disposals++;
                _journal.Disposed(Disposals == 1);
            }
        }
    }
}
