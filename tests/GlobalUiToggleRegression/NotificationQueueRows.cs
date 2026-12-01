using System;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (S4): fake-clock rows drive the production queue, vanilla-policy intake and stock claims.
    /// Ownership and tint rows use Core's real resolver so the queue cannot inherit HANDS FULL's gate.
    /// </summary>
    internal static class NotificationQueueRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                TipPolicyIsConsumedOnce(assert);
                UrgentCardsWinSelection(assert);
                DedupeRefreshesWithoutReordering(assert);
                OverflowExpiresWithoutHistory(assert);
                RepeatedStatusDoesNotStarveTips(assert);
                QueueOwnershipIsIndependentOfHandsFull(assert);
                OwnerLossBalancesClaimsAndClearsIntake(assert);
                TintTouchesOnlyStockOwners(assert);
                PolishSkipsOnlyCardSubtrees(assert);
            }
            finally
            {
                Reset();
            }
        }

        private static void TipPolicyIsConsumedOnce(Action<bool, string> assert)
        {
            var clock = new Clock();
            var queue = NewQueue(clock);
            var stock = new Stock();
            var intake = new NotificationIntake<string>(queue, stock.Claims);
            intake.SetOwnership(true, stock.Tip, stock.Global, stock.Status);

            assert(!intake.OnTip("Unobserved", "No policy", false, true)
                && intake.UnobservedTipCount == 1 && queue.AliveCount(NotificationLane.Tip) == 0,
                "NQ1: an original tip with no observed policy result must enqueue nothing and count as unobserved.");

            intake.ObserveTipPolicy(false);
            assert(!intake.OnTip("Saved tip", "Already seen", false, true)
                && queue.AliveCount(NotificationLane.Tip) == 0,
                "NQ1: a rejected saved-tip policy result must never enqueue a card.");

            intake.ObserveTipPolicy(true);
            assert(intake.OnTip("Saved tip", "First sight", false, true)
                && queue.AliveCount(NotificationLane.Tip) == 1,
                "NQ1: an accepted saved-tip policy result must enqueue exactly one card.");
            NotificationEntry accepted = queue.GetVisible(NotificationLane.Tip, 0);
            assert(accepted.Tier == NotificationTier.Info && accepted.Duration == 7.05f,
                "NQ1: an accepted non-warning must use the Info tier and vanilla hint clip lifetime.");

            clock.Now = 0.5f;
            assert(!intake.OnTip("Unobserved", "No policy", false, true)
                && !intake.OnTip("Saved tip", "First sight", false, true)
                && queue.AliveCount(NotificationLane.Tip) == 1 && accepted.LastPostAt == 0f
                && intake.UnobservedTipCount == 3,
                "NQ1: a policy observation is consumed once; a later unobserved call must not add or refresh.");

            intake.ObserveTipPolicy(true);
            assert(intake.OnTip("Warning", "Hazard", true, true)
                && queue.AliveCount(NotificationLane.Tip) == 2
                && queue.GetVisible(NotificationLane.Tip, 0).Tier == NotificationTier.Warning
                && queue.GetVisible(NotificationLane.Tip, 0).Duration == 6.95f,
                "NQ1: an accepted warning must keep its Warning tier and vanilla warning clip lifetime.");

            // Another mod's DisplayTip postfix calls DisplayTip again: the nested CanTipDisplay and
            // postfix both run inside the outer call's, before the outer postfix.
            queue = NewQueue(clock);
            stock = new Stock();
            intake = new NotificationIntake<string>(queue, stock.Claims);
            intake.SetOwnership(true, stock.Tip, stock.Global, stock.Status);
            intake.ObserveTipPolicy(true);
            intake.ObserveTipPolicy(false);
            assert(!intake.OnTip("Nested", "Rejected", false, true) && queue.AliveCount(NotificationLane.Tip) == 0,
                "NQ1: a nested tip must be paired with its own rejected policy result, not the outer one.");
            assert(intake.OnTip("Outer", "Accepted", false, true) && queue.AliveCount(NotificationLane.Tip) == 1
                && queue.GetVisible(NotificationLane.Tip, 0).Header == "Outer" && intake.UnobservedTipCount == 0,
                "NQ1: an accepted outer tip must survive a rejected nested tip and enqueue exactly one card.");

            intake.ObserveTipPolicy(true);
            assert(!intake.OnTip("Skipped", "Original did not run", true, false)
                && queue.AliveCount(NotificationLane.Tip) == 1 && intake.UnobservedTipCount == 0,
                "NQ1: a nested call whose original was skipped must enqueue nothing and consume no policy result.");
            assert(intake.OnTip("After skip", "Outer accepted", true, true) && queue.AliveCount(NotificationLane.Tip) == 2,
                "NQ1: the outer tip must consume its own accepted result after a skipped nested call.");
            assert(!intake.OnTip("Skipped", "Nothing observed", false, false) && intake.UnobservedTipCount == 0,
                "NQ1: a skipped original never reached CanTipDisplay, so it must not count as unobserved.");

            intake.OnGlobal("Announcement");
            intake.OnStatus("Status");
            intake.TipLaneLive = false;
            int version = queue.Version;
            intake.TipLaneLive = false;
            assert(queue.AliveCount(NotificationLane.Tip) == 0 && queue.AliveCount(NotificationLane.Global) == 1
                && queue.AliveCount(NotificationLane.Status) == 1 && queue.Version == version,
                "NQ1: switching the tip lane off must drop only its tip cards, once; global and status entries stay.");
            intake.ObserveTipPolicy(true);
            assert(!intake.OnTip("Stock only", "Lane off", false, true) && queue.AliveCount(NotificationLane.Tip) == 0,
                "NQ1: with the tip lane off an accepted tip stays stock only and must enqueue nothing.");
        }

        private static void UrgentCardsWinSelection(Action<bool, string> assert)
        {
            var clock = new Clock();
            var queue = NewQueue(clock);
            for (int i = 0; i < 3; i++)
            {
                clock.Now = i * 0.1f;
                queue.Post(NotificationLane.Tip, NotificationTier.Warning, "Warning " + i, "Hazard");
            }
            clock.Now = 0.3f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Hint A", "Ordinary");
            clock.Now = 0.4f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Hint B", "Ordinary");
            assert(AllVisibleAre(queue, NotificationTier.Warning) && queue.Overflow(NotificationLane.Tip) == 2,
                "NQ2: three visible warnings must stay visible when newer infos arrive; infos only add overflow.");

            clock.Now = 0f;
            var ranks = new NotificationQueue(new NotificationDurations(4f, 2f, 3f, 1f), () => clock.Now);
            NotificationTier[] tiers = { NotificationTier.Danger, NotificationTier.Warning, NotificationTier.Global, NotificationTier.Info };
            for (int tier = 0; tier < tiers.Length; tier++)
            {
                for (int i = 0; i < 3; i++)
                    ranks.Post(NotificationLane.Tip, tiers[tier], tiers[tier] + " " + i, "Rank");
            }
            assert(AllVisibleAre(ranks, NotificationTier.Danger),
                "NQ2: Danger must outrank Warning, Global and Info in the same lane, even when older by sequence.");
            clock.Now = 1f;
            ranks.Tick();
            assert(AllVisibleAre(ranks, NotificationTier.Warning),
                "NQ2: after dangers expire, Warning must outrank Global and Info in the same lane.");
            clock.Now = 2f;
            ranks.Tick();
            assert(AllVisibleAre(ranks, NotificationTier.Global),
                "NQ2: after warnings expire, Global must outrank Info in the same lane.");
            clock.Now = 3f;
            ranks.Tick();
            assert(AllVisibleAre(ranks, NotificationTier.Info),
                "NQ2: hidden infos must become visible when all higher-ranked entries expire.");

            clock.Now = 0f;
            var display = NewQueue(clock);
            for (int i = 0; i < tiers.Length; i++)
            {
                clock.Now = i * 0.1f;
                display.Post(NotificationLane.Tip, tiers[i], tiers[i].ToString(), "Display");
            }
            assert(display.GetVisible(NotificationLane.Tip, 0).Tier == NotificationTier.Global
                && display.GetVisible(NotificationLane.Tip, 1).Tier == NotificationTier.Warning
                && display.GetVisible(NotificationLane.Tip, 2).Tier == NotificationTier.Danger,
                "NQ2: rank selects the visible set, but creation time orders its cards newest first.");

            clock.Now = 0f;
            var full = NewQueue(clock);
            for (int i = 0; i < 16; i++)
                full.Post(NotificationLane.Tip, NotificationTier.Warning, "Warning " + i, "Full");
            full.Post(NotificationLane.Tip, NotificationTier.Info, "Incoming info", "Lowest rank");
            assert(full.AliveCount(NotificationLane.Tip) == 16 && AllVisibleAre(full, NotificationTier.Warning)
                && full.Overflow(NotificationLane.Tip) == 13,
                "NQ2: a lower-ranked incoming card must not evict a warning from a full alive lane.");
            clock.Now = 6.95f;
            full.Tick();
            assert(full.AliveCount(NotificationLane.Tip) == 0,
                "NQ2: full-lane eviction must drop the incoming info, not hide it until the warnings expire.");
        }

        private static void DedupeRefreshesWithoutReordering(Action<bool, string> assert)
        {
            var clock = new Clock();
            var queue = NewQueue(clock);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Header", "Body");
            NotificationEntry first = queue.GetVisible(NotificationLane.Tip, 0);
            long sequence = first.Sequence;
            int version = queue.Version;
            float expiry = first.ExpiresAt;

            clock.Now = 1.5f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info,
                new string("Header".ToCharArray()), new string("Body".ToCharArray()));
            assert(queue.AliveCount(NotificationLane.Tip) == 1 && ReferenceEquals(first, queue.GetVisible(NotificationLane.Tip, 0))
                && first.LastPostAt == 1.5f && first.ExpiresAt == 1.5f + 7.05f && first.ExpiresAt > expiry
                && first.CreatedAt == 0f && first.Sequence == sequence && queue.Version == version,
                "NQ3: ordinal-identical text at +1.5s must refresh expiry, not identity, creation time, sequence or Version.");

            clock.Now = 3.5f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Header", "Body");
            assert(queue.AliveCount(NotificationLane.Tip) == 1 && first.LastPostAt == 3.5f && queue.Version == version,
                "NQ3: the inclusive 2s window must be measured from LastPostAt, not CreatedAt.");

            clock.Now = 5.501f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Header", "Body");
            assert(queue.AliveCount(NotificationLane.Tip) == 2 && queue.Version == version + 1
                && queue.GetVisible(NotificationLane.Tip, 0).Sequence > sequence
                && ReferenceEquals(first, queue.GetVisible(NotificationLane.Tip, 1)),
                "NQ3: more than 2s after the last post must add another alive card and bump Version.");

            queue.Post(NotificationLane.Tip, NotificationTier.Info, "header", "Body");
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Header", "body");
            queue.Post(NotificationLane.Global, NotificationTier.Global, "Header", "Body");
            assert(queue.AliveCount(NotificationLane.Tip) == 4 && queue.AliveCount(NotificationLane.Global) == 1
                && queue.GetVisible(NotificationLane.Global, 0).Duration == 6.95f,
                "NQ3: dedupe must compare both text fields ordinally and must not cross lanes.");
            int globalVersion = queue.Version;
            clock.Now += 1.5f;
            queue.Post(NotificationLane.Global, NotificationTier.Global, "Header", "Body");
            assert(queue.AliveCount(NotificationLane.Global) == 1 && queue.Version == globalVersion
                && queue.GetVisible(NotificationLane.Global, 0).ExpiresAt == clock.Now + 6.95f,
                "NQ3: the Global lane must also refresh identical text without changing Version.");

            clock.Now = 30f;
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Header", "Body");
            assert(queue.AliveCount(NotificationLane.Tip) == 1
                && queue.GetVisible(NotificationLane.Tip, 0).CreatedAt == 30f,
                "NQ3: posting before Tick must not refresh or retain an already expired card.");
        }

        private static void OverflowExpiresWithoutHistory(Action<bool, string> assert)
        {
            var clock = new Clock();
            var queue = NewQueue(clock);
            for (int i = 0; i < 5; i++)
            {
                clock.Now = i * 0.5f;
                queue.Post(NotificationLane.Tip, NotificationTier.Info, "Info " + i, "Overflow");
            }
            assert(queue.AliveCount(NotificationLane.Tip) == 5 && queue.VisibleCount(NotificationLane.Tip) == 3
                && queue.Overflow(NotificationLane.Tip) == 2
                && queue.GetVisible(NotificationLane.Tip, 0).Header == "Info 4"
                && queue.GetVisible(NotificationLane.Tip, 1).Header == "Info 3"
                && queue.GetVisible(NotificationLane.Tip, 2).Header == "Info 2",
                "NQ4: five infos must give three visible cards, newest at index zero, and overflow two.");

            int version = queue.Version;
            clock.Now = 7.05f;
            assert(queue.Tick() && queue.Version == version + 1 && queue.AliveCount(NotificationLane.Tip) == 4
                && queue.VisibleCount(NotificationLane.Tip) == 3 && queue.Overflow(NotificationLane.Tip) == 1
                && queue.GetVisible(NotificationLane.Tip, 0).Header == "Info 4",
                "NQ4: a hidden entry must expire at its own deadline and decrease overflow without displacing visible cards.");
            version = queue.Version;
            assert(!queue.Tick() && queue.Version == version,
                "NQ4: a Tick with no expiry must report no change and preserve Version.");
            clock.Now = 0.5f + 7.05f;
            queue.Tick();
            assert(queue.AliveCount(NotificationLane.Tip) == 3 && queue.Overflow(NotificationLane.Tip) == 0,
                "NQ4: the last hidden expiry must remove the overflow badge, not retain unseen history.");
            clock.Now = 1f + 7.05f;
            queue.Tick();
            assert(queue.VisibleCount(NotificationLane.Tip) == 2 && queue.GetVisible(NotificationLane.Tip, 1).Header == "Info 3",
                "NQ4: a visible expiry must invalidate the cached visible indices.");

            clock.Now = 0f;
            var bounded = NewQueue(clock);
            for (int i = 0; i < 20; i++)
            {
                clock.Now = i * 0.1f;
                bounded.Post(NotificationLane.Tip, NotificationTier.Info, "Info " + i, "Capacity");
            }
            assert(bounded.AliveCount(NotificationLane.Tip) == 16 && bounded.Overflow(NotificationLane.Tip) == 13
                && bounded.GetVisible(NotificationLane.Tip, 0).Header == "Info 19",
                "NQ4: twenty distinct posts must retain at most sixteen alive entries and show the newest admitted card.");
            clock.Now = 7.05f;
            assert(!bounded.Tick() && bounded.AliveCount(NotificationLane.Tip) == 16,
                "NQ4: equal-rank capacity eviction must remove the oldest entries, not newer ones.");
            clock.Now = 0.4f + 7.05f;
            assert(bounded.Tick() && bounded.AliveCount(NotificationLane.Tip) == 15,
                "NQ4: after evicting four oldest entries, the fifth original post must be the first retained expiry.");

            clock.Now = 0f;
            var ties = NewQueue(clock);
            for (int i = 0; i < 5; i++)
                ties.Post(NotificationLane.Tip, NotificationTier.Info, "Tie " + i, "Same frame");
            clock.Now = 1f;
            version = ties.Version;
            ties.Post(NotificationLane.Tip, NotificationTier.Info, "Tie 0", "Same frame");
            assert(ties.GetVisible(NotificationLane.Tip, 0).Header == "Tie 4"
                && ties.GetVisible(NotificationLane.Tip, 1).Header == "Tie 3"
                && ties.GetVisible(NotificationLane.Tip, 2).Header == "Tie 2" && ties.Version == version,
                "NQ4: sequence breaks creation-time ties; refreshing a hidden card must not promote or reorder it.");
            ties.Clear();
            assert(ties.Version == version + 1 && ties.AliveCount(NotificationLane.Tip) == 0
                && ties.VisibleCount(NotificationLane.Tip) == 0 && ties.Overflow(NotificationLane.Tip) == 0,
                "NQ4: Clear must invalidate cards and visible/overflow counts and bump Version.");
        }

        private static void RepeatedStatusDoesNotStarveTips(Action<bool, string> assert)
        {
            var clock = new Clock { Now = -0.25f };
            var queue = new NotificationQueue(new NotificationDurations(30f, 30f, 30f, 4.52f), () => clock.Now);
            queue.Post(NotificationLane.Tip, NotificationTier.Info, "Before", "Keep this tip");
            NotificationEntry before = queue.GetVisible(NotificationLane.Tip, 0);
            float beforeExpiry = before.ExpiresAt;
            queue.Post(NotificationLane.Global, NotificationTier.Global, null, "Announcement");
            NotificationEntry global = queue.GetVisible(NotificationLane.Global, 0);
            float globalExpiry = global.ExpiresAt;
            clock.Now = 0f;
            const string literal = "Drowning";
            queue.PostStatus(literal);
            NotificationEntry status = queue.GetVisible(NotificationLane.Status, 0);
            long sequence = status.Sequence;
            NotificationEntry during = null;
            float duringExpiry = 0f;
            bool stable = true;
            for (int frame = 1; frame <= 625; frame++)
            {
                clock.Now = frame * 0.016f;
                if (frame == 313)
                {
                    queue.Post(NotificationLane.Tip, NotificationTier.Info, "During", "Keep this tip too");
                    during = queue.GetVisible(NotificationLane.Tip, 0);
                    duringExpiry = during.ExpiresAt;
                }
                int version = queue.Version;
                queue.PostStatus(literal);
                stable &= !queue.Tick() && queue.Version == version && queue.AliveCount(NotificationLane.Status) == 1
                    && status.LastPostAt == clock.Now && status.ExpiresAt == clock.Now + 4.52f;
            }
            assert(stable && status.CreatedAt == 0f && status.Sequence == sequence
                && status.Header == literal && status.Body == null && status.Duration == 4.52f,
                "NQ5: the same literal every 0.016s for 10s must keep one live status, refreshing timers without bumping Version.");
            assert(queue.AliveCount(NotificationLane.Tip) == 2 && queue.VisibleCount(NotificationLane.Tip) == 2
                && ReferenceEquals(during, queue.GetVisible(NotificationLane.Tip, 0))
                && ReferenceEquals(before, queue.GetVisible(NotificationLane.Tip, 1))
                && before.ExpiresAt == beforeExpiry && before.LastPostAt == -0.25f
                && during.ExpiresAt == duringExpiry && during.LastPostAt == 313 * 0.016f
                && queue.AliveCount(NotificationLane.Global) == 1 && ReferenceEquals(global, queue.GetVisible(NotificationLane.Global, 0))
                && global.ExpiresAt == globalExpiry && global.LastPostAt == -0.25f,
                "NQ5: status traffic must leave tips posted before/during it and global cards untouched in count, visibility and timers.");

            clock.Now = 12.5f;
            int rawVersion = queue.Version;
            queue.PostStatus(new string(literal.ToCharArray()));
            assert(queue.AliveCount(NotificationLane.Status) == 1 && status.LastPostAt == 12.5f
                && queue.Version == rawVersion,
                "NQ5: ordinal-equal raw status refreshes while alive even beyond the 2s headline window.");
            clock.Now = 12.75f;
            queue.PostStatus("Filtration\n\nFilter quality: 90%");
            NotificationEntry filter = queue.GetVisible(NotificationLane.Status, 0);
            string headline = filter.Header;
            long filterSequence = filter.Sequence;
            assert(filter.Header == "Filtration" && filter.Body == "Filter quality: 90%" && filter.Tier == NotificationTier.Danger,
                "NQ5: status splits at the first newline and trims leading newlines from the body.");
            clock.Now = 13.75f;
            int textVersion = queue.Version;
            const string changed = "Filtration\nFilter quality: 89%";
            queue.PostStatus(changed);
            assert(queue.AliveCount(NotificationLane.Status) == 2 && ReferenceEquals(headline, filter.Header)
                && ReferenceEquals(filter, queue.GetVisible(NotificationLane.Status, 0))
                && filter.Body == "Filter quality: 89%" && ReferenceEquals(filter.Raw, changed)
                && filter.CreatedAt == 12.75f && filter.Sequence == filterSequence
                && filter.LastPostAt == 13.75f && filter.ExpiresAt == 13.75f + 4.52f
                && queue.Version == textVersion + 1,
                "NQ5: a changing filter body under one headline must refresh that card and bump Version without replacing its headline or creation order.");
            clock.Now = 16f;
            queue.PostStatus("Filtration\nFilter quality: 88%");
            assert(queue.AliveCount(NotificationLane.Status) == 3,
                "NQ5: changed status text outside the 2s headline window must create a new card, not extend the old condition.");
        }

        private static void QueueOwnershipIsIndependentOfHandsFull(Action<bool, string> assert)
        {
            StartHairline(HudSurfaceMode.Auto, HudSurfaceMode.Auto, HudSurfaceMode.Auto);
            AssertCoverage(assert, true, false, true, "Notifications ours / Hotbar ours");

            StartHairline(HudSurfaceMode.Off, HudSurfaceMode.Auto, HudSurfaceMode.Auto);
            AssertCoverage(assert, true, true, false, "Notifications ours / Hotbar stock");

            StartHairline(HudSurfaceMode.Auto, HudSurfaceMode.Auto, HudSurfaceMode.Auto);
            HudSurfaceOwnership.PluginLoadedProbe = id => id == "FlipMods.HotbarPlus";
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Hotbar, "FlipMods.HotbarPlus");
            assert(HudSurfaceOwnership.OwnerOf(HudSurface.Hotbar).Kind == HudSurfaceOwnerKind.ThirdParty,
                "NQ6: the registered loaded hotbar competitor must resolve through the real Core resolver.");
            AssertCoverage(assert, true, true, false, "Notifications ours / Hotbar third-party");

            StartHairline(HudSurfaceMode.Auto, HudSurfaceMode.Off, HudSurfaceMode.Auto);
            AssertCoverage(assert, false, false, true, "Notifications stock / Hotbar ours");
            StartHairline(HudSurfaceMode.Off, HudSurfaceMode.Off, HudSurfaceMode.Auto);
            AssertCoverage(assert, false, false, false, "Notifications stock / Hotbar stock");

            StartHairline(HudSurfaceMode.Off, HudSurfaceMode.Auto, HudSurfaceMode.Auto);
            HudSurfaceOwnership.PluginLoadedProbe = id => id == "NotificationsHud";
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Notifications, "NotificationsHud");
            AssertCoverage(assert, false, false, false, "Notifications third-party / Hotbar stock");

            StartHairline(HudSurfaceMode.On, HudSurfaceMode.On, HudSurfaceMode.On);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            AssertCoverage(assert, false, false, false, "Vanilla overrides forced ownership");
        }

        private static void OwnerLossBalancesClaimsAndClearsIntake(Action<bool, string> assert)
        {
            var clock = new Clock();
            var queue = NewQueue(clock);
            var stock = new Stock();
            var intake = new NotificationIntake<string>(queue, stock.Claims);
            intake.SetOwnership(true, stock.Tip, stock.Global, stock.Status);
            assert(intake.Owned && stock.Claims.ClaimCount == 3 && stock.Suppressed == 3
                && stock.Released == 0 && stock.HandBacks == 0,
                "NQ7: gaining ownership must suppress each of the three stock objects exactly once.");
            intake.SetOwnership(true, stock.Tip, stock.Global, stock.Status);
            assert(stock.Suppressed == 3 && stock.Released == 0 && stock.HandBacks == 0,
                "NQ7: an unchanged owned sync must call no suppression, release or hand-back delegate.");

            intake.ObserveTipPolicy(true);
            intake.OnTip("Tip", "Owned", false, true);
            intake.OnGlobal("Global");
            intake.OnStatus("Status");
            assert(queue.AliveCount(NotificationLane.Tip) == 1 && queue.AliveCount(NotificationLane.Global) == 1
                && queue.AliveCount(NotificationLane.Status) == 1
                && queue.GetVisible(NotificationLane.Global, 0).Header == null
                && queue.GetVisible(NotificationLane.Global, 0).Body == "Global",
                "NQ7: each owned writer must populate only its own lane before owner loss.");
            intake.SetOwnership(false, stock.Tip, stock.Global, stock.Status);
            assert(!intake.Owned && stock.Claims.ClaimCount == 0 && stock.HandBacks == 1 && stock.HandedBackAll
                && stock.Suppressed == stock.Released && stock.EachReleased(1) && Empty(queue),
                "NQ7: owner loss must hand back the three objects once, release each once and clear every queue lane.");
            intake.SetOwnership(false, stock.Tip, stock.Global, stock.Status);
            assert(stock.HandBacks == 1 && stock.Released == 3,
                "NQ7: repeated unowned sync must not hand back or release anything again.");
            intake.ObserveTipPolicy(true);
            assert(!intake.OnTip("Unowned", "Tip", false, true) && !intake.OnGlobal("Unowned global")
                && !intake.OnStatus("Unowned status") && Empty(queue),
                "NQ7: OnTip, OnGlobal and OnStatus must enqueue nothing while unowned.");

            intake.SetOwnership(true, stock.Tip, stock.Global, stock.Status);
            assert(!intake.OnTip("After gain", "No observation", false, true),
                "NQ7: even an unowned OnTip must consume its observation before ownership returns.");
            intake.OnGlobal("Before session reset");
            intake.ObserveTipPolicy(true);
            intake.ResetSession();
            assert(intake.Owned && stock.Claims.ClaimCount == 3 && stock.Suppressed == 6 && stock.Released == 3
                && stock.HandBacks == 1 && Empty(queue)
                && !intake.OnTip("After reset", "No observation", false, true),
                "NQ7: ResetSession must clear cards and policy observation without changing ownership or claims.");
            intake.OnStatus("Before shutdown");
            intake.Shutdown();
            intake.Shutdown();
            assert(!intake.Owned && Empty(queue) && stock.Claims.ClaimCount == 0 && stock.HandBacks == 2
                && stock.ReusedBuffer && stock.Suppressed == stock.Released && stock.EachReleased(2)
                && !intake.OnGlobal("After shutdown"),
                "NQ7: Shutdown must clear intake and return all claims once, reusing the same-size hand-back array.");

            string oldPanel = new string("Panel".ToCharArray());
            string newPanel = new string("Panel".ToCharArray());
            int suppressed = 0;
            int oldReleased = 0;
            int newReleased = 0;
            var replacements = new NotificationStockClaims<string>(_ => suppressed++, target =>
            {
                if (ReferenceEquals(target, oldPanel)) oldReleased++;
                if (ReferenceEquals(target, newPanel)) newReleased++;
            });
            replacements.Sync(true, oldPanel, oldPanel, null);
            assert(suppressed == 1 && replacements.ClaimCount == 1,
                "NQ7: duplicate references and null slots must not create extra claims.");
            replacements.Sync(true, newPanel, oldPanel, null);
            assert(suppressed == 2 && replacements.ClaimCount == 2 && oldReleased == 0,
                "NQ7: value-equal but reference-distinct stock objects must hold separate claims.");
            replacements.Sync(true, newPanel, null, null);
            replacements.Sync(true, newPanel, null, null);
            assert(suppressed == 2 && oldReleased == 1 && newReleased == 0 && replacements.ClaimCount == 1,
                "NQ7: replacing the live object set must release only departed references, with no calls on the next no-op sync.");
            replacements.ReleaseAll();
            replacements.ReleaseAll();
            assert(oldReleased == 1 && newReleased == 1 && replacements.ClaimCount == 0,
                "NQ7: without a hand-back callback, ReleaseAll must release every held reference directly and only once.");
        }

        private static void TintTouchesOnlyStockOwners(Action<bool, string> assert)
        {
            StartHairline(HudSurfaceMode.Auto, HudSurfaceMode.Off, HudSurfaceMode.Off);
            AssertTint(assert, true, true, "Off mode leaves both surfaces Stock");

            StartHairline(HudSurfaceMode.Auto, HudSurfaceMode.Auto, HudSurfaceMode.Auto);
            AssertTint(assert, false, false, "Auto without competitors resolves to Y4ngzUi");
            HudSurfaceOwnership.PluginLoadedProbe = id => id == "NotificationsHud" || id == "DeskHud";
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Notifications, "NotificationsHud");
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.DeskSale, "DeskHud");
            assert(HudSurfaceOwnership.OwnerOf(HudSurface.Notifications).Kind == HudSurfaceOwnerKind.ThirdParty
                && HudSurfaceOwnership.OwnerOf(HudSurface.DeskSale).Kind == HudSurfaceOwnerKind.ThirdParty,
                "NQ8: loaded registered competitors must actually own the two surfaces through Core's resolver.");
            AssertTint(assert, false, false, "Auto yields to ThirdParty, whose hidden stock copies must not be tinted");

            HudSurfaceOwnership.ModeProvider = _ => HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            AssertTint(assert, false, false, "On overrides competitors with Y4ngzUi, not Stock");
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            AssertTint(assert, true, true, "Vanilla resolves both surfaces to Stock even with forced On and loaded competitors");

            StartHairline(HudSurfaceMode.Auto, HudSurfaceMode.Off, HudSurfaceMode.On);
            AssertTint(assert, true, false, "Stock Notifications may tint independently of an owned DeskSale");
            StartHairline(HudSurfaceMode.Auto, HudSurfaceMode.On, HudSurfaceMode.Off);
            AssertTint(assert, false, true, "Stock DeskSale may tint independently of owned Notifications");
        }

        private static void PolishSkipsOnlyCardSubtrees(Action<bool, string> assert)
        {
            var canvas = new Node(null);
            var laneRoot = new Node(canvas);
            var text = new Node(new Node(laneRoot));
            var statusRoot = new Node(canvas);
            var text2 = new Node(statusRoot);
            var text3 = new Node(new Node(canvas));
            Func<Node, Node> parentOf = node => node.Parent;

            assert(NotificationSubtree.Contains(text, laneRoot, statusRoot, parentOf)
                && NotificationSubtree.Contains(text2, laneRoot, statusRoot, parentOf)
                && NotificationSubtree.Contains(laneRoot, laneRoot, statusRoot, parentOf)
                && NotificationSubtree.Contains(statusRoot, laneRoot, statusRoot, parentOf),
                "NQ9: card texts in either lane root, and both roots, must count as the renderer's own subtree.");
            assert(!NotificationSubtree.Contains(text3, laneRoot, statusRoot, parentOf)
                && !NotificationSubtree.Contains(canvas, laneRoot, statusRoot, parentOf),
                "NQ9: a sibling overlay and the shared canvas above the lanes must stay open to the polish passes.");
            assert(!NotificationSubtree.Contains(null, laneRoot, statusRoot, parentOf)
                && !NotificationSubtree.Contains(text, null, null, parentOf),
                "NQ9: a null node, or no lane roots at all, must match nothing.");

            var cycle = new Node(null);
            cycle.Parent = cycle;
            assert(!NotificationSubtree.Contains(cycle, laneRoot, statusRoot, parentOf),
                "NQ9: a self-parent cycle must end the walk and match nothing.");
        }

        private static NotificationQueue NewQueue(Clock clock) => new NotificationQueue(NotificationDurations.Vanilla, () => clock.Now);

        private static bool AllVisibleAre(NotificationQueue queue, NotificationTier tier)
        {
            if (queue.VisibleCount(NotificationLane.Tip) != 3)
                return false;
            for (int i = 0; i < 3; i++)
            {
                if (queue.GetVisible(NotificationLane.Tip, i).Tier != tier)
                    return false;
            }
            return true;
        }

        private static bool Empty(NotificationQueue queue)
        {
            for (int i = 0; i < NotificationQueue.LaneCount; i++)
            {
                var lane = (NotificationLane)i;
                if (queue.AliveCount(lane) != 0 || queue.VisibleCount(lane) != 0 || queue.Overflow(lane) != 0)
                    return false;
            }
            return true;
        }

        private static void AssertCoverage(Action<bool, string> assert, bool queue, bool notice, bool hotbar, string context)
        {
            assert(StatusTextCoverageGate.NotificationQueueActive == queue
                && StatusTextCoverageGate.HandsFullNoticeActive == notice && HotbarSurfaceGate.HotbarOwned == hotbar
                && !(HotbarSurfaceGate.HotbarOwned && StatusTextCoverageGate.HandsFullNoticeActive),
                "NQ6: queue ownership must follow Notifications alone and HANDS FULL must have one owner: " + context + ".");
        }

        private static void AssertTint(Action<bool, string> assert, bool notifications, bool desk, string context)
        {
            assert(NotificationTintGate.MayTintNotifications == notifications && NotificationTintGate.MayTintDeskSale == desk
                && NotificationTintGate.MayTint(HudSurface.Notifications) == notifications
                && NotificationTintGate.MayTint(HudSurface.DeskSale) == desk,
                "NQ8: preset tint is allowed iff that surface's owner kind is Stock: " + context + ".");
        }

        private static void StartHairline(HudSurfaceMode hotbar, HudSurfaceMode notifications, HudSurfaceMode desk)
        {
            Reset();
            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Hotbar ? hotbar
                : surface == HudSurface.Notifications ? notifications : surface == HudSurface.DeskSale ? desk : HudSurfaceMode.Auto;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
        }

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }

        private sealed class Clock
        {
            internal float Now;
        }

        private sealed class Node
        {
            internal Node Parent;

            internal Node(Node parent)
            {
                Parent = parent;
            }
        }

        /// <summary>#1523 (S4): counting delegates observe claims on string objects without engine stand-ins.</summary>
        private sealed class Stock
        {
            internal readonly string Tip = "tip-panel";
            internal readonly string Global = "global-panel";
            internal readonly string Status = "status-panel";
            internal readonly NotificationStockClaims<string> Claims;
            internal int Suppressed;
            internal int Released;
            internal int HandBacks;
            internal bool HandedBackAll = true;
            internal bool ReusedBuffer = true;
            private readonly int[] _released = new int[3];
            private object[] _lastBuffer;

            internal Stock()
            {
                Claims = new NotificationStockClaims<string>(_ => Suppressed++, Release, HandBack);
            }

            internal bool EachReleased(int count) => _released[0] == count && _released[1] == count && _released[2] == count;

            private void Release(string target)
            {
                Released++;
                if (ReferenceEquals(target, Tip)) _released[0]++;
                if (ReferenceEquals(target, Global)) _released[1]++;
                if (ReferenceEquals(target, Status)) _released[2]++;
            }

            private void HandBack(object[] objects, Action restore)
            {
                HandBacks++;
                HandedBackAll &= objects.Length == 3 && Array.IndexOf(objects, Tip) >= 0
                    && Array.IndexOf(objects, Global) >= 0 && Array.IndexOf(objects, Status) >= 0;
                ReusedBuffer &= _lastBuffer == null || ReferenceEquals(_lastBuffer, objects);
                _lastBuffer = objects;
                restore();
                restore();
            }
        }
    }
}
