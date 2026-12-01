using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>#1523 S10: the real queue/replay/ownership seam, with a recording typed prefab view.</summary>
    internal static class NotificationPrefabRows
    {
        // Core's HudNotificationPrefabRenderer.HideFallbackSeconds, which NotificationRenderer passes in.
        private const float HideFallback = 0.25f;
        private const float Frame = 1f / 60f;

        internal static void Run(Action<bool, string> assert)
        {
            MapsLanePoolsAndClearsUnusedCards(assert);
            LearnsHideLengthsPerLaneAndView(assert);
            ZeroHideKeepsVanillaExpiry(assert);
            RefreshAfterHideRestoresStatusOnce(assert);
            OwnershipLossHandsBackBeforePaint(assert);
            ShiftOntoHiddenSlotShowsOnce(assert);
            MoveUpOntoHiddenSlotShowsOnce(assert);
            ShorterClipKeepsFadeLatched(assert);
            MirrorsPlayerInfoOntoStatusLaneOnly(assert);
            StatusLaneEasesTowardIntendedPlayerInfo(assert);
            StockStatusTextFollowsTheFrameLine(assert);
        }

        private static void MapsLanePoolsAndClearsUnusedCards(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var view = new RecordingView();
            var replay = new NotificationPrefabReplay(HideFallback);
            replay.Replay(view, queue, 1f);
            for (int i = 0; i < 4; i++)
            {
                queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Tip" + i, "Body" + i);
                queue.PostStatus("Status" + i + "\nDetail" + i);
            }
            queue.Post(NotificationLane.Global, NotificationTier.Global, null, "Leaving");
            queue.Post(NotificationLane.Global, NotificationTier.Warning, null, "Storm");
            queue.Post(NotificationLane.Global, NotificationTier.Danger, "Company", "Orders");
            view.ClearWrites();
            replay.Replay(view, queue, 1f);

            bool cards = true;
            for (int i = 0; i < 3; i++)
            {
                string suffix = i == 0 ? "  +1" : string.Empty;
                Card tip = view.Cards[0, i];
                Card status = view.Cards[2, i];
                cards &= tip.Active && tip.Warning && tip.Header == "Tip" + (3 - i) + suffix && tip.Body == "Body" + (3 - i)
                    && status.Active && status.Warning && status.Header == "Status" + (3 - i) + suffix && status.Body == "Detail" + (3 - i);
                for (int lane = 0; lane < 3; lane++)
                    cards &= view.Writes[lane, i] == 1;
            }
            cards &= view.Cards[1, 0].Body == "Company  Orders" && view.Cards[1, 0].Warning
                && view.Cards[1, 1].Body == "WARNING  Storm" && view.Cards[1, 1].Warning
                && view.Cards[1, 2].Body == "NOTICE  Leaving" && !view.Cards[1, 2].Warning;
            assert(cards, "S10-N1: all three prefab pools must show newest first, split tip/status text, labelled globals, alert flags and overflow only on card zero.");

            queue.Post(NotificationLane.Global, NotificationTier.Danger, null, "Danger");
            replay.Replay(view, queue, 1f);
            assert(view.Cards[1, 0].Header == string.Empty && view.Cards[1, 0].Body == "DANGER  Danger  +1",
                "S10-N1: a headerless Danger announcement must use its tier label and put overflow in the Global prefab's only text field.");

            queue.ClearLane(NotificationLane.Tip);
            queue.ClearLane(NotificationLane.Global);
            queue.ClearLane(NotificationLane.Status);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Fresh", "One card");
            view.ClearWrites();
            replay.Replay(view, queue, 1f);
            bool cleared = view.Cards[0, 0].Active && !view.Cards[0, 0].Warning && view.Cards[0, 0].Header == "Fresh";
            for (int lane = 0; lane < 3; lane++)
            {
                for (int index = 0; index < 3; index++)
                {
                    if (lane != 0 || index != 0)
                        cleared &= !view.Cards[lane, index].Active && view.Cards[lane, index].Header == string.Empty
                            && view.Cards[lane, index].Body == string.Empty && !view.Cards[lane, index].Warning;
                    cleared &= view.Writes[lane, index] == 1;
                }
            }
            assert(cleared, "S10-N1: retiring entries must clear all eight unused cards, old warning state and overflow in the same replay.");
        }

        private static void LearnsHideLengthsPerLaneAndView(Action<bool, string> assert)
        {
            for (int laneIndex = 0; laneIndex < 2; laneIndex++)
            {
                NotificationLane lane = (NotificationLane)laneIndex;
                HudNotificationLane target = (HudNotificationLane)laneIndex;
                var clock = new Clock();
                NotificationQueue queue = Queue(clock);
                var view = new RecordingView { HideSeconds = 0.6f };
                var replay = new NotificationPrefabReplay(HideFallback);
                replay.Replay(view, queue, 1f);
                queue.Post(lane, NotificationTier.Info, "First", "Learn the clip");
                replay.Replay(view, queue, 1f);
                float expires = queue.GetVisible(lane, 0).ExpiresAt;
                PaintAt(clock, queue, replay, view, expires - 0.26f);
                bool fallback = view.Count(target, HudMotionCue.Hide) == 0;
                PaintAt(clock, queue, replay, view, expires - 0.25f);
                fallback &= view.Count(target, HudMotionCue.Hide) == 1;
                PaintAt(clock, queue, replay, view, expires);
                queue.Post(lane, NotificationTier.Info, "Second", "Use the learned clip");
                replay.Replay(view, queue, 1f);
                expires = queue.GetVisible(lane, 0).ExpiresAt;
                PaintAt(clock, queue, replay, view, expires - 0.61f);
                bool learned = view.Count(target, HudMotionCue.Hide) == 1;
                PaintAt(clock, queue, replay, view, expires - 0.6f);
                learned &= view.Count(target, HudMotionCue.Hide) == 2 && view.Cards[laneIndex, 0].Active;
                PaintAt(clock, queue, replay, view, expires - 0.01f);
                learned &= view.Count(target, HudMotionCue.Hide) == 2 && view.Cards[laneIndex, 0].Active;
                PaintAt(clock, queue, replay, view, expires);
                learned &= !view.Cards[laneIndex, 0].Active;
                assert(fallback && learned,
                    "S10-N2: " + lane + " must learn a real 0.6 s Hide return after the first 0.25 s fallback, hide later cards 0.6 s before expiry, and retain them until vanilla expiry.");

                NotificationLane other = lane == NotificationLane.Tip ? NotificationLane.Global : NotificationLane.Tip;
                queue.Post(other, NotificationTier.Info, "Other lane", "Independent timing");
                replay.Replay(view, queue, 1f);
                expires = queue.GetVisible(other, 0).ExpiresAt;
                PaintAt(clock, queue, replay, view, expires - 0.6f);
                bool isolated = view.Count((HudNotificationLane)other, HudMotionCue.Hide) == 0;
                queue.Clear();
                var replacement = new RecordingView { HideSeconds = 0.6f };
                replay.Replay(replacement, queue, 1f);
                queue.Post(lane, NotificationTier.Info, "New view", "Reset timing");
                replay.Replay(replacement, queue, 1f);
                expires = queue.GetVisible(lane, 0).ExpiresAt;
                PaintAt(clock, queue, replay, replacement, expires - 0.6f);
                isolated &= replacement.Count(target, HudMotionCue.Hide) == 0;
                PaintAt(clock, queue, replay, replacement, expires - 0.25f);
                isolated &= replacement.Count(target, HudMotionCue.Hide) == 1;
                assert(isolated, "S10-N2: learned Hide timing must not leak into another lane or another bound view.");
            }
        }

        private static void ZeroHideKeepsVanillaExpiry(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var view = new RecordingView { HideSeconds = 0f };
            var replay = new NotificationPrefabReplay(HideFallback);
            replay.Replay(view, queue, 1f);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip", "Fallback");
            queue.Post(NotificationLane.Global, NotificationTier.Global, null, "Fallback");
            queue.PostStatus("Drowning");
            replay.Replay(view, queue, 1f);
            float statusExpires = queue.GetVisible(NotificationLane.Status, 0).ExpiresAt;
            float globalExpires = queue.GetVisible(NotificationLane.Global, 0).ExpiresAt;
            float tipExpires = queue.GetVisible(NotificationLane.Tip, 0).ExpiresAt;
            PaintAt(clock, queue, replay, view, NotificationThemeRules.StatusHoldSeconds);
            bool fallback = view.Count(HudNotificationLane.Status, HudMotionCue.Hide) == 1 && view.Cards[2, 0].Active;
            PaintAt(clock, queue, replay, view, statusExpires - 0.01f);
            fallback &= view.Cards[2, 0].Active;
            PaintAt(clock, queue, replay, view, statusExpires);
            fallback &= !view.Cards[2, 0].Active;
            PaintAt(clock, queue, replay, view, globalExpires - 0.25f);
            PaintAt(clock, queue, replay, view, tipExpires - 0.25f);
            fallback &= view.Count(HudNotificationLane.Global, HudMotionCue.Hide) == 1 && view.Count(HudNotificationLane.Tip, HudMotionCue.Hide) == 1;
            PaintAt(clock, queue, replay, view, globalExpires - 0.01f);
            fallback &= view.Cards[1, 0].Active && view.Cards[0, 0].Active;
            PaintAt(clock, queue, replay, view, globalExpires);
            fallback &= !view.Cards[1, 0].Active && view.Cards[0, 0].Active;
            PaintAt(clock, queue, replay, view, tipExpires);
            fallback &= !view.Cards[0, 0].Active;
            assert(fallback, "S10-N3: a zero Hide return must preserve the vanilla expiry of every lane, including the status hold-to-expiry fallback.");
        }

        private static void RefreshAfterHideRestoresStatusOnce(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var view = new RecordingView { HideSeconds = 0.6f };
            var replay = new NotificationPrefabReplay(HideFallback);
            replay.Replay(view, queue, 1f);
            queue.PostStatus("Drowning\nGet air");
            replay.Replay(view, queue, 1f);
            clock.Now = 1f;
            queue.PostStatus("Drowning\nGet air");
            replay.Replay(view, queue, 1f);
            bool held = view.Count(HudNotificationLane.Status, HudMotionCue.Show) == 1
                && view.Count(HudNotificationLane.Status, HudMotionCue.Warning) == 1 && view.WarningFollowsShow();
            float holdEnd = queue.GetVisible(NotificationLane.Status, 0).LastPostAt + NotificationThemeRules.StatusHoldSeconds;
            PaintAt(clock, queue, replay, view, holdEnd);
            held &= view.Count(HudNotificationLane.Status, HudMotionCue.Hide) == 1;
            clock.Now = holdEnd + 0.1f;
            queue.PostStatus("Drowning\nGet air");
            replay.Replay(view, queue, 1f);
            replay.Replay(view, queue, 1f);
            bool recovered = view.Cards[2, 0].Active && view.Count(HudNotificationLane.Status, HudMotionCue.Show) == 2
                && view.Count(HudNotificationLane.Status, HudMotionCue.Warning) == 1;
            holdEnd = queue.GetVisible(NotificationLane.Status, 0).LastPostAt + NotificationThemeRules.StatusHoldSeconds;
            PaintAt(clock, queue, replay, view, holdEnd - 0.01f);
            recovered &= view.Count(HudNotificationLane.Status, HudMotionCue.Hide) == 1;
            PaintAt(clock, queue, replay, view, holdEnd);
            recovered &= view.Count(HudNotificationLane.Status, HudMotionCue.Hide) == 2;
            PaintAt(clock, queue, replay, view, holdEnd + 0.59f);
            recovered &= view.Cards[2, 0].Active;
            PaintAt(clock, queue, replay, view, holdEnd + 0.6f);
            recovered &= !view.Cards[2, 0].Active && queue.VisibleCount(NotificationLane.Status) == 1;
            assert(held && recovered,
                "S10-N4: a status refresh before Hide must not replay Show; after Hide it must Show exactly once without Warning, Hide once at the new hold end, then retire after the returned clip without shortening queue life.");
        }

        private static void OwnershipLossHandsBackBeforePaint(Action<bool, string> assert)
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudThemePackages.ResetForTests();
            var view = new RecordingView();
            HudThemePackages.Register(new RecordingPackage(view));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
            var binding = new NotificationThemeBinding(HudSurface.Notifications);
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            int claims = 0;
            int releases = 0;
            int handbacks = 0;
            bool releasedBeforeHandback = false;
            var stock = new NotificationStockClaims<string>(_ => claims++, _ => releases++, (targets, restore) =>
            {
                handbacks++;
                releasedBeforeHandback = view.Disposals == 1 && binding.Slot.Attachment == null && targets.Length == 3;
                restore();
            });
            var intake = new NotificationIntake<string>(queue, stock);
            var root = new Transform();
            binding.Apply(true, root, intake, "tip", "global", "status");
            var replay = new NotificationPrefabReplay(HideFallback);
            replay.Replay(binding.Slot.Attachment as IHudNotificationView, queue, 1f);
            intake.OnStatus("Drowning");
            replay.Replay(binding.Slot.Attachment as IHudNotificationView, queue, 1f);
            bool owned = binding.Slot.Attachment is IHudNotificationView && view.Cards[2, 0].Active && claims == 3;
            binding.Apply(false, root, intake, "tip", "global", "status");
            // No paint, queue tick or later frame has run since ownership was lost.
            assert(owned && releasedBeforeHandback && handbacks == 1 && releases == 3 && stock.ClaimCount == 0
                && !intake.Owned && !binding.Bound && view.Disposals == 1 && queue.VisibleCount(NotificationLane.Status) == 0,
                "S10-N5: ownership loss with a typed prefab bound must dispose it before the same-call stock handback and discard transient cards, without waiting for Paint.");
            binding.Apply(false, root, intake, "tip", "global", "status");
            assert(handbacks == 1 && releases == 3 && view.Disposals == 1,
                "S10-N5: repeated unowned updates must not dispose or hand stock back twice.");
        }

        private static void ShiftOntoHiddenSlotShowsOnce(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var view = new RecordingView();
            var replay = new NotificationPrefabReplay(HideFallback);
            replay.Replay(view, queue, 1f);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "First", "Leaves first");
            replay.Replay(view, queue, 1f);
            float firstExpires = queue.GetVisible(NotificationLane.Tip, 0).ExpiresAt;
            clock.Now = 1f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Second", "Stays");
            replay.Replay(view, queue, 1f);
            // Pushed onto a slot whose last clip was never Hide: nothing replays.
            bool shifted = view.Count(HudNotificationLane.Tip, 1, HudMotionCue.Show) == 0 && view.Cards[0, 1].Header == "First";

            // Card 1 plays Hide for First, then deactivates at its expiry: its graphics stay at Hide's end.
            PaintAt(clock, queue, replay, view, firstExpires - HideFallback);
            PaintAt(clock, queue, replay, view, firstExpires);
            shifted &= view.Count(HudNotificationLane.Tip, 1, HudMotionCue.Hide) == 1 && !view.Cards[0, 1].Active;

            clock.Now = firstExpires + 0.05f;
            queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Third", "Arrives");
            replay.Replay(view, queue, 1f);
            replay.Replay(view, queue, 1f);
            bool restored = view.Cards[0, 1].Active && view.Cards[0, 1].Header == "Second"
                && view.Count(HudNotificationLane.Tip, 1, HudMotionCue.Show) == 1
                && view.Count(HudNotificationLane.Tip, 1, HudMotionCue.Warning) == 0
                && view.Count(HudNotificationLane.Tip, 0, HudMotionCue.Warning) == 1 && view.WarningFollowsShow();
            assert(shifted && restored,
                "S10-N6: an arrival that pushes a live tip onto a slot whose last clip was Hide (deactivated since) must play Show there exactly once, without Warning; a push onto a never-hidden slot plays nothing.");
        }

        private static void MoveUpOntoHiddenSlotShowsOnce(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var view = new RecordingView();
            var replay = new NotificationPrefabReplay(HideFallback);
            replay.Replay(view, queue, 1f);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Older", "Reposted");
            replay.Replay(view, queue, 1f);
            clock.Now = 1f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Newer", "Leaves first");
            replay.Replay(view, queue, 1f);
            // A dedupe repost keeps the older entry on card 1 but outlives the newer one on card 0.
            clock.Now = 1.5f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Older", "Reposted");
            replay.Replay(view, queue, 1f);
            NotificationEntry newer = queue.GetVisible(NotificationLane.Tip, 0);
            NotificationEntry older = queue.GetVisible(NotificationLane.Tip, 1);
            float newerExpires = newer.ExpiresAt;
            float olderExpires = older.ExpiresAt;
            bool setup = newer.Header == "Newer" && older.Header == "Older" && olderExpires > newerExpires + 0.25f;

            // Both arrivals played Show on card 0; the newer one's Hide leaves that slot hidden.
            PaintAt(clock, queue, replay, view, newerExpires - HideFallback);
            setup &= view.Count(HudNotificationLane.Tip, 0, HudMotionCue.Hide) == 1 && view.Count(HudNotificationLane.Tip, 0, HudMotionCue.Show) == 2
                && view.Count(HudNotificationLane.Tip, 1, HudMotionCue.Show) == 0;
            PaintAt(clock, queue, replay, view, newerExpires);
            PaintAt(clock, queue, replay, view, newerExpires + 0.05f);
            bool restored = view.Cards[0, 0].Active && view.Cards[0, 0].Header == "Older" && !view.Cards[0, 1].Active
                && view.Count(HudNotificationLane.Tip, 0, HudMotionCue.Show) == 3
                && view.Count(HudNotificationLane.Tip, HudMotionCue.Warning) == 0
                && view.Count(HudNotificationLane.Tip, HudMotionCue.Hide) == 1;
            PaintAt(clock, queue, replay, view, olderExpires - HideFallback);
            restored &= view.Count(HudNotificationLane.Tip, 0, HudMotionCue.Hide) == 2 && view.Count(HudNotificationLane.Tip, HudMotionCue.Show) == 3;
            assert(setup && restored,
                "S10-N7: a live tip that moves up onto a slot whose last clip was Hide must play Show there exactly once, without Warning, then its own Hide at its fade start.");
        }

        private static void ShorterClipKeepsFadeLatched(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var view = new RecordingView { HideSeconds = 0.15f };
            var replay = new NotificationPrefabReplay(HideFallback);
            replay.Replay(view, queue, 1f);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "First", "Fallback lead");
            replay.Replay(view, queue, 1f);
            float expires = queue.GetVisible(NotificationLane.Tip, 0).ExpiresAt;
            // The first Hide fires on the 0.25 s fallback lead and returns 0.15 s; the card stays faded.
            for (float now = expires - HideFallback; now < expires; now += 0.01f)
                PaintAt(clock, queue, replay, view, now);
            PaintAt(clock, queue, replay, view, expires);
            bool latched = view.Count(HudNotificationLane.Tip, HudMotionCue.Show) == 1 && view.Count(HudNotificationLane.Tip, HudMotionCue.Hide) == 1
                && !view.Cards[0, 0].Active;

            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Second", "Learned lead");
            replay.Replay(view, queue, 1f);
            expires = queue.GetVisible(NotificationLane.Tip, 0).ExpiresAt;
            PaintAt(clock, queue, replay, view, expires - 0.16f);
            latched &= view.Count(HudNotificationLane.Tip, HudMotionCue.Hide) == 1;
            PaintAt(clock, queue, replay, view, expires - 0.15f);
            latched &= view.Count(HudNotificationLane.Tip, HudMotionCue.Hide) == 2 && view.Count(HudNotificationLane.Tip, HudMotionCue.Show) == 2;
            assert(latched,
                "S10-N8: a Hide clip shorter than the lead it fired on must not end that fade early (no extra Show or Hide); the next tip hides on the learned 0.15 s lead.");
        }

        // #1523 amendment 28: vanilla's status text fades with the PlayerInfo HUDElement; tips and globals follow no element.
        private static void MirrorsPlayerInfoOntoStatusLaneOnly(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var view = new RecordingView();
            var replay = new NotificationPrefabReplay(HideFallback);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Tip", "Body");
            queue.Post(NotificationLane.Global, NotificationTier.Global, null, "Leaving");
            queue.PostStatus("Drowning\nGet air");
            replay.Replay(view, queue, 0.4f);
            bool follows = view.LaneAlpha[2] == 0.4f && view.Cards[2, 0].Active;
            clock.Now += Frame;
            replay.Replay(view, queue, 0f);
            follows &= view.LaneAlpha[2] < 0.4f && view.LaneAlpha[2] > 0f
                && view.Cards[0, 0].Active && view.Cards[1, 0].Active && view.Cards[2, 0].Active
                && view.LaneAlphaWrites[0] == 0 && view.LaneAlphaWrites[1] == 0;

            // Mid-fade, a newly bound view starts at the current target, not at the old view's eased value; the
            // replaced view and an unbound replay get nothing, and the next bind starts at its target again.
            int replacedWrites = view.LaneAlphaWrites[2];
            var replacement = new RecordingView();
            replay.Replay(replacement, queue, 0.25f);
            bool rebound = replacement.LaneAlpha[2] == 0.25f && replacement.LaneAlphaWrites[0] == 0 && replacement.LaneAlphaWrites[1] == 0;
            int boundWrites = replacement.LaneAlphaWrites[2];
            replay.Replay(null, queue, 0.5f);
            rebound &= view.LaneAlphaWrites[2] == replacedWrites && replacement.LaneAlphaWrites[2] == boundWrites && replacement.LaneAlpha[2] == 0.25f;
            clock.Now += Frame;
            replay.Replay(view, queue, 0.75f);
            rebound &= view.LaneAlpha[2] == 0.75f && view.LaneAlphaWrites[2] == replacedWrites + 1;
            assert(follows && rebound,
                "S10-N9: a bound view's replays must write the PlayerInfo fade to the Status lane only, never Tip or Global, and keep the cards active; a newly bound view starts at the given target (0.4, then 0.25 mid-fade), and neither the replaced view nor an unbound replay is written.");
        }

        // #1523 amendment 28 (S10 R1): under Hairline the Vitals prefab's claim holds PlayerInfo's group (the vitals
        // root) at 0 while vanilla intends 1, so the renderer gives the replay vanilla's intended target and the
        // replay runs HUDManager's HUDElement lerp (10 per second, snapped within 0.001) toward it, as the Vitals
        // prefab layer does. Frames are 60 Hz on the queue's clock.
        private static void StatusLaneEasesTowardIntendedPlayerInfo(Action<bool, string> assert)
        {
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var view = new RecordingView();
            var replay = new NotificationPrefabReplay(HideFallback);
            queue.PostStatus("Drowning\nGet air");
            replay.Replay(view, queue, 1f);
            bool shown = view.LaneAlpha[2] == 1f;
            for (int frame = 0; frame < 30; frame++)
            {
                clock.Now += Frame;
                replay.Replay(view, queue, 1f);
                shown &= view.LaneAlpha[2] == 1f;
            }

            // Vanilla fades PlayerInfo out: one frame lands on Lerp(1, 0, 10/60) = 5/6, a second replay in the same
            // frame (session reset, then paint) steps nothing, and the lane keeps easing until it snaps to 0.
            clock.Now += Frame;
            replay.Replay(view, queue, 0f);
            float first = view.LaneAlpha[2];
            replay.Replay(view, queue, 0f);
            bool fadesOut = Math.Abs(first - 5f / 6f) < 1e-4f && view.LaneAlpha[2] == first;
            float previous = first;
            for (int frame = 2; frame <= 40; frame++)
            {
                clock.Now += Frame;
                replay.Replay(view, queue, 0f);
                float alpha = view.LaneAlpha[2];
                if (frame == 6)
                    fadesOut &= Math.Abs(alpha - MathF.Pow(5f / 6f, 6)) < 1e-4f;
                if (frame <= 30)
                    fadesOut &= alpha < previous && alpha > 0f;
                previous = alpha;
            }
            fadesOut &= view.LaneAlpha[2] == 0f;

            // Back in: one frame lands on 1/6, and a frame longer than 0.1 s lands on the target.
            clock.Now += Frame;
            replay.Replay(view, queue, 1f);
            bool fadesIn = Math.Abs(view.LaneAlpha[2] - 1f / 6f) < 1e-4f;
            clock.Now += 0.5f;
            replay.Replay(view, queue, 1f);
            fadesIn &= view.LaneAlpha[2] == 1f;
            assert(shown && fadesOut && fadesIn,
                "S10-N10: the Status lane must follow vanilla's intended PlayerInfo alpha, not the claimed group's 0: 1 while vanilla intends 1, then 5/6 one 60 Hz frame into a fade toward 0 (unchanged by a second replay that frame), (5/6)^6 at frame 6, still above 0 at frame 30 and exactly 0 by frame 40; back toward 1 it reads 1/6 after one frame and 1 after a 0.5 s frame.");
        }

        // #1954 (C10): under Immersive the frame's warning line is the notification view. While Notifications is ours and the
        // status writer is patched, the stock status panel is held hidden and the line prints the status; with Status Text
        // Coverage Off the panel and the line are handed back; with no status writer (the renderer passes no status panel)
        // the panel is never taken, while the tip and global panels still are.
        private static void StockStatusTextFollowsTheFrameLine(Action<bool, string> assert)
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudThemePackages.ResetForTests();
            var line = new FrameNoticeView();
            HudThemePackages.Register(new RecordingPackage(line, HudTheme.Immersive));
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            HudSurfaceOwnership.Resolve();
            var clock = new Clock();
            NotificationQueue queue = Queue(clock);
            var held = new List<string>();
            var stock = new NotificationStockClaims<string>(held.Add, target => held.Remove(target));
            var intake = new NotificationIntake<string>(queue, stock);
            var binding = new NotificationThemeBinding(HudSurface.Notifications);
            var replay = new NotificationPrefabReplay(HideFallback);
            var root = new Transform();

            binding.Apply(StatusTextCoverageGate.NotificationQueueActive, root, intake, "tip", "global", "status");
            intake.OnStatus("Drowning\nGet air");
            replay.Replay(binding.Slot.Attachment as IHudNotificationView, queue, 1f);
            line.Line.Step(clock.Now);
            bool hidden = held.Contains("status") && stock.ClaimCount == 3;
            bool printed = ReferenceEquals(binding.Slot.Attachment, line) && line.Line.Active
                && line.Line.Lane == NotificationLane.Status && line.Line.Text == "DROWNING  GET AIR";
            assert(hidden && printed,
                $"C10-N1: under Immersive with Notifications ours and the status writer patched, the stock status panel must be claimed with the tip and global panels and the frame's warning line must print the status as DROWNING  GET AIR (hidden {hidden}, printed {printed}, text '{line.Line.Text}').");

            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Notifications ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            bool gate = StatusTextCoverageGate.NotificationQueueActive;
            binding.Apply(gate, root, intake, "tip", "global", "status");
            bool handedBack = !gate && held.Count == 0 && stock.ClaimCount == 0 && line.Disposals == 1 && !binding.Bound
                && !intake.OnStatus("Drowning\nGet air") && queue.VisibleCount(NotificationLane.Status) == 0;
            assert(handedBack,
                $"C10-N2: with Status Text Coverage Off under Immersive the stock status panel must not stay claimed: it must be handed back with the tip and global panels, the frame's line disposed once and a status written afterwards queue nothing (handed back {handedBack}).");

            HudSurfaceOwnership.ModeProvider = null;
            HudSurfaceOwnership.Resolve();
            var heldUnpatched = new List<string>();
            var unpatched = new NotificationStockClaims<string>(heldUnpatched.Add, target => heldUnpatched.Remove(target));
            var unpatchedIntake = new NotificationIntake<string>(Queue(clock), unpatched);
            unpatchedIntake.SetOwnership(StatusTextCoverageGate.NotificationQueueActive, "tip", "global", null);
            bool kept = StatusTextCoverageGate.NotificationQueueActive && unpatched.ClaimCount == 2
                && heldUnpatched.Contains("tip") && heldUnpatched.Contains("global") && !heldUnpatched.Contains("status");
            assert(kept,
                $"C10-N3: where the status writer is not patched the renderer passes no status panel, so the stock status text must stay unclaimed while the tip and global panels are claimed (kept {kept}).");

            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudThemePackages.ResetForTests();
            TestThemePackages.InstallCustomThemes();
        }

        private static NotificationQueue Queue(Clock clock) => new NotificationQueue(NotificationDurations.Vanilla, () => clock.Now);

        private static void PaintAt(Clock clock, NotificationQueue queue, NotificationPrefabReplay replay, RecordingView view, float now)
        {
            clock.Now = now;
            queue.Tick();
            replay.Replay(view, queue, 1f);
        }

        private sealed class Clock
        {
            internal float Now;
        }

        private struct Card
        {
            internal string Header;
            internal string Body;
            internal bool Warning;
            internal bool Active;
        }

        private sealed class RecordingView : HudSurfaceAttachment, IHudNotificationView
        {
            internal readonly Card[,] Cards = new Card[3, 3];
            internal readonly int[,] Writes = new int[3, 3];
            private readonly List<(HudNotificationLane Lane, int Index, HudMotionCue Cue)> _cues = new List<(HudNotificationLane, int, HudMotionCue)>();
            internal float HideSeconds = 0.25f;
            internal int Disposals;
            internal readonly float[] LaneAlpha = { 1f, 1f, 1f };
            internal readonly int[] LaneAlphaWrites = new int[3];

            public void SetCard(HudNotificationLane lane, int index, string header, string body, bool warning, bool active)
            {
                Cards[(int)lane, index] = new Card { Header = header, Body = body, Warning = warning, Active = active };
                Writes[(int)lane, index]++;
            }

            public float PlayShow(HudNotificationLane lane, int index) => Play(lane, index, HudMotionCue.Show, 0.2f);
            public float PlayHide(HudNotificationLane lane, int index) => Play(lane, index, HudMotionCue.Hide, HideSeconds);
            public float PlayWarning(HudNotificationLane lane, int index) => Play(lane, index, HudMotionCue.Warning, 0.9f);

            public void SetLaneAlpha(HudNotificationLane lane, float alpha)
            {
                LaneAlpha[(int)lane] = alpha;
                LaneAlphaWrites[(int)lane]++;
            }

            private float Play(HudNotificationLane lane, int index, HudMotionCue cue, float seconds)
            {
                if (!Cards[(int)lane, index].Active)
                    throw new InvalidOperationException("A cue must address a live card, not query an invalid index.");
                _cues.Add((lane, index, cue));
                return seconds;
            }

            internal int Count(HudNotificationLane lane, HudMotionCue cue) => Count(lane, -1, cue);

            // index -1: any card of the lane.
            internal int Count(HudNotificationLane lane, int index, HudMotionCue cue)
            {
                int count = 0;
                foreach (var played in _cues)
                    if (played.Lane == lane && (index < 0 || played.Index == index) && played.Cue == cue)
                        count++;
                return count;
            }

            internal bool WarningFollowsShow()
            {
                for (int i = 0; i < _cues.Count; i++)
                {
                    if (_cues[i].Cue == HudMotionCue.Warning && (i == 0 || _cues[i - 1].Cue != HudMotionCue.Show
                        || _cues[i - 1].Lane != _cues[i].Lane || _cues[i - 1].Index != _cues[i].Index))
                        return false;
                }
                return true;
            }

            internal void ClearWrites() => Array.Clear(Writes, 0, Writes.Length);
            public override void Dispose() => Disposals++;
        }

        // The Immersive frame's warning line as the replay feeds it: the nine slots into a VisorNoticeLine, a fixed advance per character.
        private sealed class FrameNoticeView : HudSurfaceAttachment, IHudNotificationView, IVisorNotificationEntries
        {
            internal readonly Y4NGZUI.Themes.Immersive.VisorNoticeLine Line = new Y4NGZUI.Themes.Immersive.VisorNoticeLine(text => text.Length * 10f);
            internal int Disposals;

            public void SetEntry(HudNotificationLane lane, int index, NotificationEntry entry) => Line.Set((NotificationLane)lane, index, entry);
            public void SetCard(HudNotificationLane lane, int index, string header, string body, bool warning, bool active) { }
            public float PlayShow(HudNotificationLane lane, int index) => 0.2f;
            public float PlayHide(HudNotificationLane lane, int index) => 0.25f;
            public float PlayWarning(HudNotificationLane lane, int index) => 0f;
            public void SetLaneAlpha(HudNotificationLane lane, float alpha) { }
            public override void Dispose() => Disposals++;
        }

        private sealed class RecordingPackage : HudThemePackage
        {
            private readonly RecordingRenderer _renderer;

            internal RecordingPackage(HudSurfaceAttachment view, HudTheme theme = HudTheme.Hairline) : base(theme, theme.ToString())
            {
                _renderer = new RecordingRenderer(view);
            }

            public override bool IsAvailable => true;
            public override HudSurfaceRenderer GetRenderer(HudSurface surface) => surface == HudSurface.Notifications ? _renderer : null;
        }

        private sealed class RecordingRenderer : HudSurfaceRenderer
        {
            private readonly HudSurfaceAttachment _view;

            internal RecordingRenderer(HudSurfaceAttachment view)
            {
                _view = view;
            }

            public override HudSurfaceAttachment Attach(Transform root) => _view;
        }
    }
}
