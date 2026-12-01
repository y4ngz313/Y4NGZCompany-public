using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Bootstrap;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Lifecycle;
using Y4NGZCore.Modules.Quota;
using static TestRun;

namespace ModuleLifecycleRegression
{
    /// <summary>
    /// What the split into separate plugin assemblies takes away and what has to replace it.
    ///
    /// <para>Two guarantees are not free with one assembly per plugin: the six per-frame
    /// systems run in a fixed order and the seven shutdowns run in a fixed order. Each of those
    /// is something a mechanism has to provide, and this suite is the mechanism's proof. It also
    /// pins Monitor Takeover's quota handoff flag.</para>
    ///
    /// <para>The tests execute the real Core sources, the handoff source and LethalCCTV's
    /// round-event table, and read no other file; the Harmony owner ids, LethalCCTV's owner and
    /// the save keys are pinned as literals against the compiled constants.</para>
    /// </summary>
    internal static class Program
    {
        private static int Main()
        {
            TickOrderIsTheDeclaredOrderNotTheRegistrationOrder();
            HandshakeTicksBeforeEveryFeature();
            TheTrailingSlotTicksLastWhicheverOrderFeaturesLoadIn();
            EqualOrderResolvesByRegistrationAndIsReproducible();
            TwoHostsPumpingOneFrameRunEverySubscriberOnce();
            OneHostsTeardownStopsItsOwnSubscribersOnTheSurvivingHostsPump();
            ATornDownOwnerCannotReRegister();
            AThrowingSubscriberNeverSkipsTheOnesAfterIt();
            AThrowingSubscriberIsWarnedOnceNotEveryFrame();
            TeardownRunsInOrderAndExactlyOnce();
            TeardownIsolatesEachSubscriber();
            TeardownIsScopedToTheOwnersTheHostNames();
            TeardownWithNoOwnersNamedIsTheMonolithsWholeSet();
            TickCostIsBilledPerSubscriberAndReportedOncePerCooldown();
            TickFaultsGoToEachOwnersOwnSink();

            RoundEventSubscribersRunInOrderTiesInSubscriptionOrder();
            AThrowingRoundEventSubscriberWarnsItsOwnerOnceAndLaterOnesRun();
            EndOfGameReachesSubscribersOncePerRound();
            CctvReactionsRunOnTheirMomentAtTheirOrder();
            CctvReactionsNameTheirHandlerAndOwnerWhenTheyThrow();
            CctvReactionsSubscribeOnceAndStopAtTeardown();

            LogGateOnceIsFalseForARepeatedKey();
            LogGateEveryWaitsOutItsWindow();
            LogGateClearRoundReArmsRoundKeysNotSessionKeys();

            HandoffAnyPendingFollowsTheTakeoverFlag();
            HandoffClearAllClearsTheTakeoverFlag();
            HandoffRaisesOnTransitionsOnly();
            HandoffNotificationCannotAbortTheRollover();

            SaveKeysAreByteIdenticalToWhatShipped();
            HarmonyIdsAreThreeDistinctOwners();

            AStrayTeardownStripsAnOwnerForTheRestOfTheProcessAndSaysNothing();

            return Exit("ModuleLifecycleRegression");
        }

        // ---------------------------------------------------------------- the ordered pump

        /// <summary>
        /// An order between quota progression and ship systems that no table slot names, so the
        /// order rows below cover a gap value as well as the named slots.
        /// </summary>
        private const int UnnamedSlotOrder = 200;

        /// <summary>
        /// An order past every named slot in both tables, so the order rows cover a subscriber
        /// that runs after the whole table as well as one in a gap.
        /// </summary>
        private const int TrailingSlotOrder = 1000;

        /// <summary>
        /// The guarantee in one line: what runs first is decided by the order table, not by
        /// which plugin's Awake happened to reach the registry first. Registering in reverse
        /// is the strongest available statement of that — "reverse" is a
        /// realistic load order, not a contrived one.
        /// </summary>
        private static void TickOrderIsTheDeclaredOrderNotTheRegistrationOrder()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, TrailingSlotOrder, "trailing", () => log.Add("trailing"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.BundyForcedCriticalBackstop, "bundy", () => log.Add("bundy"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.GameplayUiVisibility, "ui", () => log.Add("ui"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, UnnamedSlotOrder, "store", () => log.Add("store"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression, "quota", () => log.Add("quota"));
            // Core's own subscriber, registered LAST of all - the strongest form of
            // the guarantee, since it is the one that has to run FIRST.
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Core, ModuleTickOrder.ModuleHandshake, "handshake", () => log.Add("handshake"));

            ModuleTickRegistry.Tick();

            AssertSequence(
                new[] { "handshake", "quota", "store", "ship", "ui", "bundy", "trailing" },
                log,
                "The pre-split host's documented order must survive registration in reverse.");
        }

        /// <summary>
        /// The handshake's position is a <em>relative</em> guarantee, executed
        /// rather than asserted as a literal: it must run before every feature subscriber, because
        /// it is what decides whether the peer those features are about to exchange state with is
        /// speaking the same protocol.
        ///
        /// <para>Executed because a literal check on <c>ModuleTickOrder.ModuleHandshake == 50</c>
        /// proves nothing about ordering — the table's own doc says the absolute numbers are not
        /// the contract. This registers the real constants into the real registry and reads back
        /// what actually runs first.</para>
        ///
        /// <para>It also registers the handshake under <see cref="ModuleHarmonyIds.Core"/> while
        /// the features are under their own owners, which is the arrangement that keeps a feature
        /// plugin's teardown from sweeping the handshake out with it.</para>
        /// </summary>
        private static void HandshakeTicksBeforeEveryFeature()
        {
            (string Label, string Owner, int Order)[] entries =
            {
                ("quota", ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression),
                ("store", ModuleHarmonyIds.ShipSystems, UnnamedSlotOrder),
                ("ship", ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems),
                ("ui", ModuleHarmonyIds.Contracted, ModuleTickOrder.GameplayUiVisibility),
                ("bundy", ModuleHarmonyIds.Contracted, ModuleTickOrder.BundyForcedCriticalBackstop),
                ("trailing", ModuleHarmonyIds.Contracted, TrailingSlotOrder),
                ("handshake", ModuleHarmonyIds.Core, ModuleTickOrder.ModuleHandshake),
            };

            // Every rotation of the registration order. Whichever plugin's Awake wins the race,
            // the handshake still runs first.
            for (int rotation = 0; rotation < entries.Length; rotation++)
            {
                Fresh();
                var log = new List<string>();

                for (int i = 0; i < entries.Length; i++)
                {
                    (string label, string owner, int order) = entries[(i + rotation) % entries.Length];
                    ModuleTickRegistry.RegisterTick(owner, order, label, () => log.Add(label));
                }

                ModuleTickRegistry.Tick();

                Assert(log.Count == entries.Length,
                    $"Every subscriber must run (rotation {rotation}).");
                Assert(log.Count > 0 && log[0] == "handshake",
                    "The module handshake must tick before every feature subscriber, whatever "
                    + $"order the plugins registered in (rotation {rotation} ran '{(log.Count > 0 ? log[0] : "<nothing>")}' first).");

                int handshakeAt = log.IndexOf("handshake");
                int quotaAt = log.IndexOf("quota");
                Assert(handshakeAt >= 0 && quotaAt >= 0 && handshakeAt < quotaAt,
                    "The handshake must precede quota progression, the first feature slot "
                    + $"(rotation {rotation}).");
            }

            Fresh();
        }

        /// <summary>
        /// The order table decides the position for every registration order a mod folder can
        /// produce, not only the reversed one above: the subscriber with the highest order ticks
        /// last in all of them.
        /// </summary>
        private static void TheTrailingSlotTicksLastWhicheverOrderFeaturesLoadIn()
        {
            // Every permutation of "which feature registered first" that a mod folder can
            // produce. Six entries is 720 orders; a shuffle would prove less for no less work.
            string[] labels = { "quota", "store", "ship", "ui", "bundy", "trailing" };
            int[] orders =
            {
                ModuleTickOrder.QuotaProgression,
                UnnamedSlotOrder,
                ModuleTickOrder.ShipSystems,
                ModuleTickOrder.GameplayUiVisibility,
                ModuleTickOrder.BundyForcedCriticalBackstop,
                TrailingSlotOrder,
            };

            foreach (int[] permutation in Permutations(Enumerable.Range(0, labels.Length).ToArray()))
            {
                Fresh();
                var log = new List<string>();
                foreach (int index in permutation)
                {
                    int captured = index;
                    ModuleTickRegistry.RegisterTick(
                        ModuleHarmonyIds.Contracted, orders[captured], labels[captured], () => log.Add(labels[captured]));
                }

                ModuleTickRegistry.Tick();

                if (log.Count != labels.Length || log[log.Count - 1] != "trailing")
                {
                    Fail("The trailing slot must tick last for every possible registration "
                         + $"order; it did not for [{string.Join(",", permutation)}] -> [{string.Join(",", log)}].");
                    return;
                }
            }

            Pass("The trailing slot ticks last for all 720 registration orders.");
        }

        /// <summary>
        /// Two subscribers at the same slot must run in registration order, the same way on
        /// every run and every machine. This is not decoration: <c>List&lt;T&gt;.Sort</c> is
        /// introsort and is not stable, so an implementation that sorted on the order value
        /// alone would order equals arbitrarily — and "arbitrarily" for a pump means a
        /// heisenbug that reproduces on one machine in ten.
        /// </summary>
        private static void EqualOrderResolvesByRegistrationAndIsReproducible()
        {
            for (int run = 0; run < 50; run++)
            {
                Fresh();
                var log = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    string label = "same" + i;
                    ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.ShipSystems, label, () => log.Add(label));
                }

                ModuleTickRegistry.Tick();

                var expected = Enumerable.Range(0, 12).Select(i => "same" + i).ToArray();
                if (!log.SequenceEqual(expected))
                {
                    Fail($"Equal-order subscribers must run in registration order; run {run} gave "
                         + $"[{string.Join(",", log)}].");
                    return;
                }
            }

            Pass("Equal-order subscribers run in registration order, reproducibly.");
        }

        /// <summary>
        /// The registry runs at most once per frame however many hosts pump it.
        ///
        /// <para>Every host pumps
        /// the WHOLE registry, not just its own owner's subscribers, because the
        /// <see cref="ModuleTickOrder"/> sequence has to hold across all of them and per-owner
        /// pumping would hand that ordering to Unity's script execution order. The cost of that
        /// choice is that N hosts would otherwise run every subscriber N times a frame — the
        /// quota tick, the ship-systems tick and the gameplay-UI publish all doubled, with
        /// nothing on screen or in the log to say so.</para>
        ///
        /// <para>Both halves are asserted: the repeat is suppressed, and the NEXT frame is not.
        /// A latch that never released would be just as silent and considerably worse.</para>
        /// </summary>
        private static void TwoHostsPumpingOneFrameRunEverySubscriberOnce()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression, "quota", () => log.Add("quota"));
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "ship", () => log.Add("ship"));

            // Frame 7: Contracted's host reaches LateUpdate first, then Ship Systems'.
            int first = ModuleTickRegistry.Tick(7);
            int second = ModuleTickRegistry.Tick(7);

            Assert(first == 2, $"The first host to pump a frame runs both subscribers; ran {first}.");
            Assert(second == 0, $"The second host pumping the SAME frame must run nothing; ran {second}.");
            AssertSequence(new[] { "quota", "ship" }, log,
                "Two hosts pumping one frame must produce exactly one ordered pass.");

            // Frame 8: the other host happens to get there first. The latch must have released.
            log.Clear();
            int nextFrame = ModuleTickRegistry.Tick(8);
            Assert(nextFrame == 2, $"The next frame must run both subscribers again; ran {nextFrame}.");
            AssertSequence(new[] { "quota", "ship" }, log,
                "The frame latch must release, and the order must be the same every frame.");

            // The unscoped overload is the harness's, and must stay unconditional.
            log.Clear();
            Assert(ModuleTickRegistry.Tick() == 2 && ModuleTickRegistry.Tick() == 2,
                "Tick() with no frame token must stay unconditional; it is what the harness and "
                + "any deliberate 'run the pump now' caller rely on.");
        }

        /// <summary>
        /// Tearing an owner down removes its subscribers, so a surviving
        /// host stops ticking them.
        ///
        /// <para>Latching alone is not enough with a host per plugin. The Ship Systems host
        /// can be destroyed while Contracted's lives, for instance by another mod's
        /// <c>GameObject.Find</c> cleanup. Without removal the survivor's pump would keep
        /// invoking the dead plugin's tick subscribers every frame, forever, against state the
        /// teardown had just dismantled — no exception, no log line, just a torn-down system
        /// being driven.</para>
        ///
        /// <para>Both directions are asserted: the dead owner's subscriber stops, and the
        /// survivor's keeps running. A fix that silenced both would pass a one-sided test and
        /// would be a far worse bug.</para>
        /// </summary>
        private static void OneHostsTeardownStopsItsOwnSubscribersOnTheSurvivingHostsPump()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression, "quota", () => log.Add("quota"));
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.ShipSystems, ModuleTeardownOrder.ShipSystems, "shipDown", () => log.Add("shipDown"));

            ModuleTickRegistry.Tick(1);
            AssertSequence(new[] { "quota", "ship" }, log, "Both hosts' subscribers run before any teardown.");

            // The Ship Systems host dies; Contracted's is still alive and still pumping.
            log.Clear();
            ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.ShipSystems);
            AssertSequence(new[] { "shipDown" }, log, "Only the torn-down owner's shutdown runs.");

            log.Clear();
            int ran = ModuleTickRegistry.Tick(2);
            AssertSequence(new[] { "quota" }, log,
                "The surviving host's pump must not tick a torn-down owner's subscribers.");
            Assert(ran == 1, $"Only the surviving owner's subscriber should run; ran {ran}.");

            // And the survivor can still tear itself down afterwards.
            log.Clear();
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Contracted, ModuleTeardownOrder.GameplayUiVisibility, "contractedDown",
                () => log.Add("contractedDown"));
            ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.Contracted);
            AssertSequence(new[] { "contractedDown" }, log,
                "Tearing one owner down must not have latched or removed the other's.");
        }

        /// <summary>
        /// The stated semantics for the other half: an owner that has torn
        /// down may not register again.
        ///
        /// <para>Refusal, not silent acceptance. The alternative — accepting the registration and
        /// letting the entry sit in the list — puts a subscriber belonging to a shut-down plugin
        /// back into a pump that a surviving host still drives, which is precisely the defect
        /// removal exists to fix. <c>Add</c> already answers <c>false</c> for "did not register"
        /// (a null callback), no shipped call site branches on the result, and a throw here would
        /// propagate into whatever ran during shutdown.</para>
        ///
        /// <para>Nothing in the shipped runtime registers after its own teardown, so this pins a
        /// guard against a future bug rather than a behaviour anything relies on — and
        /// <see cref="ModuleTickRegistry.ResetForTests"/> clears the latch, so a harness that
        /// tears down and re-registers is unaffected. That last part is asserted, because a guard
        /// that leaked into the harness would make every later test in this file lie.</para>
        /// </summary>
        private static void ATornDownOwnerCannotReRegister()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.ShipSystems, ModuleTeardownOrder.ShipSystems, "shipDown", () => { });
            ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.ShipSystems);

            bool tick = ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "zombie", () => log.Add("zombie"));
            bool teardown = ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.ShipSystems, ModuleTeardownOrder.ShipSystems, "zombieDown", () => log.Add("zombieDown"));

            Assert(!tick, "A torn-down owner's tick registration must be refused.");
            Assert(!teardown, "A torn-down owner's teardown registration must be refused.");

            ModuleTickRegistry.Tick(1);
            Assert(log.Count == 0, "A refused registration must never be invoked.");

            // An owner that never tore down is untouched by the latch.
            Assert(ModuleTickRegistry.RegisterTick(
                    ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression, "live", () => { }),
                "The latch must be per owner; a live owner must still be able to register.");

            // And the harness reset really does clear it, or every later test here is unsound.
            ModuleTickRegistry.ResetForTests();
            Assert(ModuleTickRegistry.RegisterTick(
                    ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "afterReset", () => { }),
                "ResetForTests must clear the teardown latch as well as the registrations.");
        }

        /// <summary>
        /// A subscriber's exception must not abort the frame's pump and take every later
        /// system with it.
        /// </summary>
        private static void AThrowingSubscriberNeverSkipsTheOnesAfterIt()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression, "quota", () => log.Add("quota"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.ShipSystems, "ship",
                () => throw new InvalidOperationException("ship systems is having a day"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, TrailingSlotOrder, "trailing", () => log.Add("trailing"));

            var warnings = new List<string>();
            ModuleTickRegistry.SinkForOwner = _ => warnings.Add;
            int ran = ModuleTickRegistry.Tick();

            AssertSequence(new[] { "quota", "trailing" }, log,
                "A throwing subscriber must not skip the subscribers after it.");
            Assert(ran == 2, $"Tick must report 2 clean subscribers, reported {ran}.");
            Assert(warnings.Count == 1 && warnings[0].Contains("ship"),
                $"The throwing subscriber must be warned exactly once, by name; warned {warnings.Count} times.");
        }

        /// <summary>
        /// A tick runs every frame. A subscriber that throws every frame must produce one line,
        /// not sixty per second — the difference between a diagnostic and a log the user has to
        /// delete to play.
        /// </summary>
        private static void AThrowingSubscriberIsWarnedOnceNotEveryFrame()
        {
            Fresh();
            var warnings = new List<string>();
            ModuleTickRegistry.SinkForOwner = _ => warnings.Add;
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.ShipSystems, "ship",
                () => throw new InvalidOperationException("still having a day"));

            for (int frame = 0; frame < 600; frame++)
                ModuleTickRegistry.Tick();

            Assert(warnings.Count == 1,
                $"600 frames of the same fault must warn once; warned {warnings.Count} times.");
            Assert(warnings[0].Contains("ship") && warnings[0].Contains("still having a day"),
                "The one warning must name the subscriber and carry the original failure.");
        }

        /// <summary>
        /// The host LateUpdate that pumps the registry is billed for every subscriber, so
        /// the registry measures each call itself. A fake microsecond clock makes it exact: one
        /// subscriber spends 3 ms per call, the other 0.01 ms, and every frame is 20 ms long, so a
        /// 10 s window closes every 500 frames.
        ///
        /// <para>Asserted: a window over 0.25 ms/frame emits exactly one line, which bills the slow
        /// subscriber its own 3 ms and names it; a second over-threshold window inside the 30 s
        /// cooldown is dropped; a cheap window after the cooldown says nothing; and an expensive
        /// one after it speaks again, which is what proves the cheap window's silence was the
        /// threshold and not the cooldown.</para>
        /// </summary>
        private static void TickCostIsBilledPerSubscriberAndReportedOncePerCooldown()
        {
            Fresh();
            long clock = 0;
            long slowCost = 3000;
            const long fastCost = 10;
            const long frameLength = 20000;
            ModuleTickRegistry.TimestampFrequencyForTests = 1000000;
            ModuleTickRegistry.TimestampSourceForTests = () => clock;

            var warnings = new List<string>();
            ModuleTickRegistry.SinkForOwner = owner => owner == ModuleHarmonyIds.Core ? warnings.Add : (Action<string>)null;
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Core, ModuleTickOrder.ModuleHandshake, "fast", () => clock += fastCost);
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "slow", () => clock += slowCost);

            void Pump(int frames)
            {
                for (int frame = 0; frame < frames; frame++)
                {
                    clock += frameLength - slowCost - fastCost;
                    ModuleTickRegistry.Tick();
                }
            }

            // Frames 1-600: the first window closes at frame 501 (it opened at frame 1's start).
            Pump(600);

            Assert(warnings.Count == 1, $"One over-threshold window must emit one line, to Core's sink; emitted {warnings.Count}.");
            AssertEqual(
                "[ModuleTickRegistry.Perf] window=10.003s frames=501 total=3.010ms/frame; "
                    + ModuleHarmonyIds.ShipSystems + "/slow=3.000ms/frame max=3.000ms",
                warnings.Count > 0 ? warnings[0] : null,
                "The perf line (slow subscriber named first; the 0.01 ms one is under the 0.02 ms listing floor)");

            // Frames 601-1050: the second window closes at frame 1001, 10 s after the report.
            Pump(450);
            Assert(warnings.Count == 1, "An over-threshold window inside the 30 s cooldown must be dropped.");

            // Frames 1051-2600: windows close at 1501 (still half slow, still cooling down), 2001
            // and 2501 (cheap, cooldown over). 0.1 ms/frame is under the 0.25 ms threshold.
            slowCost = 100;
            Pump(1550);
            Assert(warnings.Count == 1, "A window where every subscriber is under 0.25 ms/frame must emit nothing.");

            // Frames 2601-3100: the window closing at 3001 is expensive again and well past the
            // cooldown, so it speaks.
            slowCost = 3000;
            Pump(500);
            Assert(warnings.Count == 2 && warnings[1].StartsWith("[ModuleTickRegistry.Perf] ", StringComparison.Ordinal),
                $"An over-threshold window after the cooldown must emit again; emitted {warnings.Count} lines in total.");

            Fresh();
        }

        /// <summary>
        /// Every plugin pumps the same registry, so a fault warning must land in the log of the
        /// plugin whose subscriber threw, not in whichever plugin last bound a sink.
        /// </summary>
        private static void TickFaultsGoToEachOwnersOwnSink()
        {
            Fresh();
            var contracted = new List<string>();
            var shipSystems = new List<string>();
            ModuleTickRegistry.SinkForOwner = owner => owner == ModuleHarmonyIds.Contracted ? contracted.Add
                : owner == ModuleHarmonyIds.ShipSystems ? shipSystems.Add : (Action<string>)null;
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression, "contracts-tick",
                () => throw new InvalidOperationException("contracts fault"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "ship-tick",
                () => throw new InvalidOperationException("ship fault"));

            ModuleTickRegistry.Tick();

            Assert(contracted.Count == 1 && contracted[0].Contains("contracts fault") && !contracted[0].Contains("ship fault"),
                $"Contracted's tick fault must reach Contracted's sink once; it got {contracted.Count} line(s).");
            Assert(shipSystems.Count == 1 && shipSystems[0].Contains("ship fault")
                    && shipSystems[0].Contains(ModuleHarmonyIds.ShipSystems),
                $"Ship Systems' tick fault must reach Ship Systems' sink once, naming its owner; it got {shipSystems.Count} line(s).");
        }

        // ---------------------------------------------------------------- round events

        /// <summary>
        /// Round events keep the tick registry's order contract whichever order the plugins
        /// subscribed in: ascending order, ties in subscription order. Another event's
        /// subscribers do not run.
        /// </summary>
        private static void RoundEventSubscribersRunInOrderTiesInSubscriptionOrder()
        {
            Fresh();
            var log = new List<string>();
            RoundEvents.Subscribe(RoundEvent.ShipLeft, ModuleHarmonyIds.Contracted, 300, "late", () => log.Add("late"));
            RoundEvents.Subscribe(RoundEvent.ShipLeft, ModuleHarmonyIds.ShipSystems, 100, "tie-first", () => log.Add("tie-first"));
            RoundEvents.Subscribe(RoundEvent.ShipReadyToLand, ModuleHarmonyIds.Core, 0, "other-event", () => log.Add("other-event"));
            RoundEvents.Subscribe(RoundEvent.ShipLeft, ModuleHarmonyIds.MonitorTakeover, 100, "tie-second", () => log.Add("tie-second"));
            RoundEvents.Subscribe(RoundEvent.ShipLeft, ModuleHarmonyIds.Core, -50, "early", () => log.Add("early"));

            RoundEvents.Raise(RoundEvent.ShipLeft);

            AssertSequence(new[] { "early", "tie-first", "tie-second", "late" }, log,
                "ShipLeft must run its own subscribers in ascending order, ties in subscription order.");
        }

        /// <summary>
        /// One plugin's throwing subscriber must not cost the others their round boundary, and
        /// its one warning belongs in that plugin's log.
        /// </summary>
        private static void AThrowingRoundEventSubscriberWarnsItsOwnerOnceAndLaterOnesRun()
        {
            Fresh();
            var log = new List<string>();
            var contracted = new List<string>();
            var core = new List<string>();
            ModuleTickRegistry.SinkForOwner = owner => owner == ModuleHarmonyIds.Contracted ? contracted.Add
                : owner == ModuleHarmonyIds.Core ? core.Add : (Action<string>)null;
            RoundEvents.Subscribe(RoundEvent.Disconnected, ModuleHarmonyIds.Contracted, 10, "broken",
                () => throw new InvalidOperationException("disconnect cleanup failed"));
            RoundEvents.Subscribe(RoundEvent.Disconnected, ModuleHarmonyIds.Core, 20, "sweep", () => log.Add("sweep"));

            RoundEvents.Raise(RoundEvent.Disconnected);

            AssertSequence(new[] { "sweep" }, log, "A throwing round-event subscriber must not stop the ones after it.");
            Assert(contracted.Count == 1 && contracted[0].Contains("broken") && contracted[0].Contains("disconnect cleanup failed"),
                $"The throw must log exactly one line, naming the subscriber and the failure, to its owner's sink; logged {contracted.Count}.");
            Assert(core.Count == 0, "Another owner's sink must not receive the line.");
        }

        /// <summary>
        /// A round-end subscriber runs once per round even if EndOfGame is raised twice, and
        /// again in the next round, which ShipLeft opens, or the next session, which
        /// SessionStarted opens.
        /// </summary>
        private static void EndOfGameReachesSubscribersOncePerRound()
        {
            Fresh();
            int ends = 0;
            RoundEvents.Subscribe(RoundEvent.EndOfGame, ModuleHarmonyIds.Contracted, 0, "report", () => ends++);

            RoundEvents.Raise(RoundEvent.ShipLeft);
            RoundEvents.Raise(RoundEvent.EndOfGame);
            RoundEvents.Raise(RoundEvent.EndOfGame);
            Assert(ends == 1, $"EndOfGame raised twice in one round must reach subscribers once; reached {ends} times.");

            RoundEvents.Raise(RoundEvent.ShipLeft);
            RoundEvents.Raise(RoundEvent.EndOfGame);
            Assert(ends == 2, $"The next round's EndOfGame must reach subscribers after ShipLeft; reached {ends} times.");

            RoundEvents.Raise(RoundEvent.EndOfGame);
            Assert(ends == 2, $"A repeat EndOfGame in the same round must stay latched; reached {ends} times.");

            RoundEvents.Raise(RoundEvent.SessionStarted);
            RoundEvents.Raise(RoundEvent.EndOfGame);
            Assert(ends == 3,
                $"A new session's EndOfGame must reach subscribers even when the last session ended before ShipReadyToLand; reached {ends} times.");
        }

        private const string LethalCctvOwner = "com.y4ngz.company.lethalcctv";

        /// <summary>LethalCCTV's round-event table, with the name of the stub handler bound to each entry.</summary>
        private static readonly (RoundEvent Moment, string Label, string Handler)[] CctvReactions =
        {
            (RoundEvent.SessionStarted, "CctvSupportState.EnsureInitialized", "support"),
            (RoundEvent.ShipLeft, "CctvPlanetCardPresentation.End", "card"),
            (RoundEvent.ShipReadyToLand, "CctvPlanetCardPresentation.End", "card"),
            (RoundEvent.SessionStarted, "SecurityDroneResponder.RegisterOnHost", "drone"),
        };

        private static void SubscribeCctvReactions(Func<string, Action> stub, Action<string> warn) =>
            CctvRoundEventSubscriptions.Subscribe(stub("support"), stub("card"), stub("drone"), warn);

        /// <summary>
        /// Each LethalCCTV reaction runs on its own moment at its declared order, which probes one
        /// order either side pin, and on no other moment.
        /// </summary>
        private static void CctvReactionsRunOnTheirMomentAtTheirOrder()
        {
            Fresh();
            var log = new List<string>();
            var warnings = new List<string>();
            foreach (int order in new[] { 709, 711, 749, 751 })
                RoundEvents.Subscribe(RoundEvent.SessionStarted, ModuleHarmonyIds.Core, order, "probe" + order, () => log.Add(order.ToString()));
            foreach (RoundEvent moment in new[] { RoundEvent.ShipLeft, RoundEvent.ShipReadyToLand })
            {
                foreach (int order in new[] { 729, 731 })
                    RoundEvents.Subscribe(moment, ModuleHarmonyIds.Core, order, "probe" + order, () => log.Add(order.ToString()));
            }

            SubscribeCctvReactions(name => () => log.Add(name), warnings.Add);

            RoundEvents.Raise(RoundEvent.SessionStarted);
            AssertSequence(new[] { "709", "support", "711", "749", "drone", "751" }, log,
                "SessionStarted must run the support driver at 710 and the drone responder at 750.");
            foreach (RoundEvent moment in new[] { RoundEvent.ShipLeft, RoundEvent.ShipReadyToLand })
            {
                log.Clear();
                RoundEvents.Raise(moment);
                AssertSequence(new[] { "729", "card", "731" }, log, $"{moment} must end the planet card at 730.");
            }

            log.Clear();
            foreach (RoundEvent moment in (RoundEvent[])Enum.GetValues(typeof(RoundEvent)))
            {
                if (moment != RoundEvent.SessionStarted && moment != RoundEvent.ShipLeft && moment != RoundEvent.ShipReadyToLand)
                    RoundEvents.Raise(moment);
            }
            AssertSequence(Array.Empty<string>(), log, "No other moment may run a LethalCCTV reaction.");
            Assert(warnings.Count == 0, $"A first subscription must not warn; it warned {warnings.Count} time(s).");
        }

        /// <summary>
        /// Each reaction's fault reaches LethalCCTV's own sink naming its moment, its label and
        /// LethalCCTV's GUID, which pins every label to its handler and the owner to the plugin.
        /// </summary>
        private static void CctvReactionsNameTheirHandlerAndOwnerWhenTheyThrow()
        {
            Fresh();
            var faults = new List<string>();
            ModuleTickRegistry.SinkForOwner = owner => owner == LethalCctvOwner ? faults.Add : (Action<string>)null;
            SubscribeCctvReactions(name => () => throw new InvalidOperationException(name + " stub"), _ => { });

            RoundEvents.Raise(RoundEvent.SessionStarted);
            RoundEvents.Raise(RoundEvent.ShipLeft);
            RoundEvents.Raise(RoundEvent.ShipReadyToLand);

            Assert(faults.Count == CctvReactions.Length,
                $"Each LethalCCTV reaction must fault once into LethalCCTV's sink; it logged {faults.Count} line(s).");
            foreach (var (moment, label, handler) in CctvReactions)
            {
                string subscriber = $"Round event {moment} subscriber '{label}' ({LethalCctvOwner}) threw";
                Assert(faults.Count(line => line.Contains(subscriber) && line.Contains(handler + " stub")) == 1,
                    $"'{label}' on {moment} must run the {handler} handler under {LethalCctvOwner}.");
            }

            ModuleTickRegistry.SinkForOwner = null;
        }

        /// <summary>
        /// A second LethalCCTV start refuses every subscription with one Warning each and doubles
        /// nothing; LethalCCTV's teardown silences all four reactions.
        /// </summary>
        private static void CctvReactionsSubscribeOnceAndStopAtTeardown()
        {
            Fresh();
            var log = new List<string>();
            var warnings = new List<string>();
            SubscribeCctvReactions(name => () => log.Add(name), warnings.Add);
            SubscribeCctvReactions(name => () => log.Add("second " + name), warnings.Add);

            Assert(warnings.Count == CctvReactions.Length,
                $"A second start must warn once per refused subscription; it warned {warnings.Count} time(s).");
            foreach (var (moment, label, _) in CctvReactions)
            {
                string refusal = $"[LethalCCTV] Round event {moment} refused subscriber '{label}'";
                Assert(warnings.Any(line => line.StartsWith(refusal, StringComparison.Ordinal)),
                    $"The second start must warn '{refusal}'.");
            }

            RoundEvents.Raise(RoundEvent.SessionStarted);
            RoundEvents.Raise(RoundEvent.ShipLeft);
            AssertSequence(new[] { "support", "drone", "card" }, log, "A second start must not add or replace a reaction.");

            log.Clear();
            ModuleTickRegistry.RunTeardown(LethalCctvOwner);
            RoundEvents.Raise(RoundEvent.SessionStarted);
            RoundEvents.Raise(RoundEvent.ShipLeft);
            RoundEvents.Raise(RoundEvent.ShipReadyToLand);
            AssertSequence(Array.Empty<string>(), log, "LethalCCTV's teardown must silence its round-event reactions.");
        }

        // ---------------------------------------------------------------- log gate

        private static void LogGateOnceIsFalseForARepeatedKey()
        {
            Fresh();
            Assert(LogGate.Once("Core.Test.missing.a"), "The first Once for a key must be true.");
            Assert(!LogGate.Once("Core.Test.missing.a"), "A second Once with the same key must be false.");
            Assert(LogGate.Once("Core.Test.missing.b"), "A different key must be true.");
        }

        private static void LogGateEveryWaitsOutItsWindow()
        {
            Fresh();
            double now = 100;
            LogGate.SecondsSourceForTests = () => now;

            Assert(LogGate.Every("Core.Test.retry", 5), "The first Every for a key must be true.");
            now = 104.9;
            Assert(!LogGate.Every("Core.Test.retry", 5), "Every must be false inside its window.");
            now = 105;
            Assert(LogGate.Every("Core.Test.retry", 5), "Every must be true once its window has passed.");
            now = 106;
            Assert(!LogGate.Every("Core.Test.retry", 5), "The window must restart from the last true.");
        }

        private static void LogGateClearRoundReArmsRoundKeysNotSessionKeys()
        {
            Fresh();
            LogGate.Once("Core.Test.round");
            LogGate.Once("Core.Test.session", LogScope.Session);

            LogGate.ClearRound();

            Assert(LogGate.Once("Core.Test.round"), "ClearRound must re-arm a Round key.");
            Assert(!LogGate.Once("Core.Test.session", LogScope.Session), "ClearRound must leave a Session key spent.");
        }

        /// <summary>
        /// The shutdown latch: the host's OnDestroy and the plugin's safety-net OnDestroy can
        /// both fire, and the second must be a no-op.
        /// </summary>
        private static void TeardownRunsInOrderAndExactlyOnce()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, TrailingSlotOrder, "trailing", () => log.Add("trailing"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.GameplayUiVisibility, "ui", () => log.Add("ui"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.Terminal, "terminal", () => log.Add("terminal"));

            Assert(!ModuleTickRegistry.HasTornDown, "The latch must start clear.");
            int ran = ModuleTickRegistry.RunTeardown();

            AssertSequence(new[] { "ship", "terminal", "ui", "trailing" }, log,
                "Teardown must run in the declared order.");
            Assert(ran == 4, $"RunTeardown must report 4, reported {ran}.");
            Assert(ModuleTickRegistry.HasTornDown, "The latch must be set after the first run.");

            Assert(ModuleTickRegistry.RunTeardown() == 0, "A second teardown must be a no-op.");
            Assert(log.Count == 4, "A second teardown must not re-run any subscriber.");
        }

        /// <summary>
        /// Each subscriber is isolated: one plugin's faulty shutdown must not strand another's,
        /// so a shutdown that throws never skips the ones after it.
        /// </summary>
        private static void TeardownIsolatesEachSubscriber()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.ShipSystems, "ship",
                () => throw new InvalidOperationException("shutdown fault"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, TrailingSlotOrder, "trailing", () => log.Add("trailing"));

            int ran = ModuleTickRegistry.RunTeardown();

            AssertSequence(new[] { "trailing" }, log,
                "A throwing shutdown must not skip the shutdowns after it.");
            Assert(ran == 1, $"RunTeardown must report 1 clean subscriber, reported {ran}.");
        }

        /// <summary>
        /// The per-plugin property, and the one a process-wide latch silently breaks.
        ///
        /// <para>There are three plugins, three host GameObjects and three
        /// <c>OnDestroy</c>s. A host that dies must tear down <em>its own</em> modules and leave
        /// the other two plugins — still loaded, still ticking — completely alone. With a single
        /// static latch the first host to die would run all three plugins' shutdowns and then
        /// set the latch, so the other two hosts' <c>OnDestroy</c> would find it already set and
        /// do nothing at all. That is two bugs in one line and neither of them logs anything.
        /// </para>
        /// </summary>
        private static void TeardownIsScopedToTheOwnersTheHostNames()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Contracted, ModuleTeardownOrder.GameplayUiVisibility, "contracted-ui", () => log.Add("contracted-ui"));
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.ShipSystems, ModuleTeardownOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.ShipSystems, ModuleTeardownOrder.Terminal, "terminal", () => log.Add("terminal"));
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.MonitorTakeover, ModuleTeardownOrder.VanillaUiThemePolish, "takeover", () => log.Add("takeover"));

            // Ship Systems' host dies first.
            int ran = ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.ShipSystems);
            AssertSequence(new[] { "ship", "terminal" }, log,
                "A host must tear down only its own modules, still in declared order.");
            Assert(ran == 2, $"Ship Systems' teardown must report 2, reported {ran}.");
            Assert(ModuleTickRegistry.HasOwnerTornDown(ModuleHarmonyIds.ShipSystems),
                "Ship Systems must be latched after its own teardown.");
            Assert(!ModuleTickRegistry.HasOwnerTornDown(ModuleHarmonyIds.Contracted)
                   && !ModuleTickRegistry.HasOwnerTornDown(ModuleHarmonyIds.MonitorTakeover),
                "One host dying must not latch the other two plugins out of their own shutdown.");
            Assert(!ModuleTickRegistry.HasTornDown,
                "HasTornDown must stay false while any owner is still live.");

            // Its OnDestroy races its plugin's safety-net OnDestroy.
            Assert(ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.ShipSystems) == 0,
                "A second teardown of the same owner must be a no-op.");
            Assert(log.Count == 2, "A second teardown must not re-run that owner's subscribers.");

            // The other two hosts die later, and theirs still runs.
            ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.Contracted);
            ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.MonitorTakeover);
            AssertSequence(new[] { "ship", "terminal", "contracted-ui", "takeover" }, log,
                "Every owner's shutdown must still run when its own host dies.");
            Assert(ModuleTickRegistry.HasTornDown,
                "HasTornDown must be true once every owner has torn down.");
        }

        /// <summary>
        /// The single-host call: one host owns all three assemblies. Naming no owner means every
        /// owner.
        /// </summary>
        private static void TeardownWithNoOwnersNamedIsTheMonolithsWholeSet()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.ShipSystems, ModuleTeardownOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.MonitorTakeover, ModuleTeardownOrder.Terminal, "takeover", () => log.Add("takeover"));
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Contracted, TrailingSlotOrder, "trailing", () => log.Add("trailing"));

            int ran = ModuleTickRegistry.RunTeardown();

            AssertSequence(new[] { "ship", "takeover", "trailing" }, log,
                "Naming no owner must run every owner, in the declared order across all of them.");
            Assert(ran == 3, $"RunTeardown() must report 3, reported {ran}.");
            Assert(ModuleTickRegistry.RunTeardown() == 0, "A second whole-set teardown must be a no-op.");
        }

        // ------------------------------------------------------- the takeover handoff state

        /// <summary>
        /// <c>AnyPending</c> is the "is anything owed?" question a consumer asks without naming the
        /// takeover, so it must follow the one flag in both directions.
        /// </summary>
        private static void HandoffAnyPendingFollowsTheTakeoverFlag()
        {
            QuotaTakeoverHandoff.ResetForTests();
            Assert(!QuotaTakeoverHandoff.AnyPending, "AnyPending must be false while nothing is owed.");

            QuotaTakeoverHandoff.QuotaJustCompleted = true;
            Assert(QuotaTakeoverHandoff.AnyPending, "AnyPending must be true while the takeover is owed.");

            QuotaTakeoverHandoff.QuotaJustCompleted = false;
            Assert(!QuotaTakeoverHandoff.AnyPending, "AnyPending must be false once the flag is cleared.");
        }

        private static void HandoffClearAllClearsTheTakeoverFlag()
        {
            QuotaTakeoverHandoff.ResetForTests();
            QuotaTakeoverHandoff.QuotaJustCompleted = true;

            QuotaTakeoverHandoff.ClearAll();

            Assert(!QuotaTakeoverHandoff.QuotaJustCompleted && !QuotaTakeoverHandoff.AnyPending,
                "ClearAll must clear the takeover flag.");
        }

        /// <summary>
        /// Edge-triggered, not level-triggered. A consumer that reacts to the handoff must not
        /// be woken by a write that changed nothing — the rollover hooks assign the flag
        /// repeatedly with the value it already holds.
        /// </summary>
        private static void HandoffRaisesOnTransitionsOnly()
        {
            QuotaTakeoverHandoff.ResetForTests();
            int raised = 0;
            QuotaTakeoverHandoff.Changed += () => raised++;

            QuotaTakeoverHandoff.QuotaJustCompleted = true;
            Assert(raised == 1, $"A real transition must raise once; raised {raised}.");

            QuotaTakeoverHandoff.QuotaJustCompleted = true;
            QuotaTakeoverHandoff.QuotaJustCompleted = true;
            Assert(raised == 1, $"Re-writing the same value must not raise; raised {raised}.");

            QuotaTakeoverHandoff.ClearAll();
            Assert(raised == 2, $"ClearAll must raise once when it changed something; raised {raised}.");

            QuotaTakeoverHandoff.ClearAll();
            Assert(raised == 2, $"ClearAll must not raise when nothing was set; raised {raised}.");

            QuotaTakeoverHandoff.ResetForTests();
        }

        /// <summary>
        /// The flag is written from inside a Harmony postfix on a vanilla quota method. A
        /// subscriber that throws must not unwind into that postfix — a notification cannot be
        /// allowed to break the rollover it is reporting — and the failure is warned about once.
        /// </summary>
        private static void HandoffNotificationCannotAbortTheRollover()
        {
            QuotaTakeoverHandoff.ResetForTests();
            Y4NGZCore.Modules.ModuleDiagnostics.ResetForTests();
            var warnings = new List<string>();
            Y4NGZCore.Modules.ModuleDiagnostics.WarningSink = warnings.Add;
            QuotaTakeoverHandoff.Changed += () => throw new InvalidOperationException("subscriber fault");

            try
            {
                QuotaTakeoverHandoff.QuotaJustCompleted = true;
                Assert(QuotaTakeoverHandoff.QuotaJustCompleted,
                    "The write must still have landed despite the throwing subscriber.");
                QuotaTakeoverHandoff.ClearAll();
                Assert(!QuotaTakeoverHandoff.QuotaJustCompleted,
                    "A second write must land too, still past the throwing subscriber.");
                Assert(warnings.Count == 1
                       && warnings[0].Contains("[QuotaRollover] Takeover handoff subscriber failed")
                       && warnings[0].Contains("subscriber fault"),
                    $"Two failing notifications must warn exactly once, naming the fault; got {warnings.Count}.");
            }
            catch (Exception ex)
            {
                Fail($"A handoff subscriber's exception escaped into the writer: {ex.Message}.");
            }
            finally
            {
                QuotaTakeoverHandoff.ResetForTests();
                Y4NGZCore.Modules.ModuleDiagnostics.ResetForTests();
            }
        }

        // -------------------------------------------------------------- frozen identifiers

        /// <summary>
        /// These two strings name data already written into players' save files. A changed key
        /// does not migrate — it reads the default, and for the Mask Man latch that means a
        /// one-shot sequence a save has already seen plays again. There is no runtime signal for
        /// that, which is why it is asserted literally.
        /// </summary>
        private static void SaveKeysAreByteIdenticalToWhatShipped()
        {
            AssertEqual("Y4NGZ_MaskManFired", QuotaSaveKeys.MaskManFired, "the Mask Man one-shot save key");
            AssertEqual("Y4NGZ_FinalEndingArmed", QuotaSaveKeys.FinalEndingArmed, "the finale armed save key");
        }

        /// <summary>
        /// The whole point of the split's separate ids: three distinct Harmony owners, so
        /// <c>UnpatchSelf()</c> in one DLL cannot strip another's patches. Contracted's must also
        /// still be the historical value or every existing install loses its config file.
        /// </summary>
        private static void HarmonyIdsAreThreeDistinctOwners()
        {
            AssertEqual("com.y4ngz.company", ModuleHarmonyIds.Contracted, "Contracted's plugin GUID");
            AssertEqual("com.y4ngz.company.shipsystems", ModuleHarmonyIds.ShipSystems, "Ship Systems' plugin GUID");
            AssertEqual("com.y4ngz.company.monitortakeover", ModuleHarmonyIds.MonitorTakeover, "Monitor Takeover's plugin GUID");
            AssertEqual("com.y4ngz.company.bundy", ModuleHarmonyIds.BundyPlugin, "Bundy's second BepInPlugin GUID");

            string[] harmonyOwners =
            {
                ModuleHarmonyIds.Contracted,
                ModuleHarmonyIds.ShipSystems,
                ModuleHarmonyIds.MonitorTakeover,
            };

            Assert(harmonyOwners.Distinct(StringComparer.Ordinal).Count() == harmonyOwners.Length,
                "The Harmony owner ids must be distinct. Sharing one means UnpatchSelf() "
                + "in any DLL unpatches the others — the failure this table exists to stop.");
        }

        /// <summary>
        /// A teardown for one owner — whoever called it and for whatever reason — is permanent
        /// and silent, executed against the real registry. The owner's subscribers vanish from a
        /// pump that keeps running, and the owner may never re-register, and nothing is written
        /// anywhere. That is why a teardown call site has to be guarded rather than merely
        /// logged.
        /// </summary>
        private static void AStrayTeardownStripsAnOwnerForTheRestOfTheProcessAndSaysNothing()
        {
            Fresh();
            var log = new List<string>();
            var warnings = new List<string>();
            ModuleTickRegistry.SinkForOwner = _ => warnings.Add;

            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Core, ModuleTickOrder.ModuleHandshake, "handshake", () => log.Add("handshake"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.ShipSystems, ModuleTeardownOrder.ShipSystems, "ship-shutdown", () => { });

            ModuleTickRegistry.Tick(1);
            AssertSequence(new[] { "handshake", "ship" }, log, "Both subscribers tick before the stray teardown.");

            // What a plugin component's OnDestroy would do if BepInEx's shared manager
            // GameObject were destroyed by another mod, with this plugin's own host still alive.
            log.Clear();
            ModuleTickRegistry.RunTeardown(ModuleHarmonyIds.ShipSystems);

            // The surviving host keeps pumping, every frame, forever.
            ModuleTickRegistry.Tick(2);
            ModuleTickRegistry.Tick(3);
            AssertSequence(new[] { "handshake", "handshake" }, log,
                "After a teardown scoped to Ship Systems, the pump keeps running and Ship Systems "
                + "is simply not in it any more.");

            Assert(!ModuleTickRegistry.RegisterTick(
                    ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "ship-again", () => log.Add("ship-again")),
                "A torn-down owner cannot come back: RegisterTick returns false and no shipped "
                + "call site reads the result, so the plugin is out of the pump for the process.");

            Assert(warnings.Count == 0,
                $"The registry emits nothing for any of this — {warnings.Count} warning(s) is a "
                + "surprise, and 0 is the point: the failure is invisible from the log, so it has "
                + "to be prevented at the call site.");

            ModuleTickRegistry.SinkForOwner = null;
        }

        // ------------------------------------------------------------------------ harness

        private static void Fresh()
        {
            ModuleTickRegistry.ResetForTests();
            RoundEvents.ResetForTests();
            LogGate.ResetForTests();
        }

        private static IEnumerable<int[]> Permutations(int[] items)
        {
            if (items.Length <= 1)
            {
                yield return items;
                yield break;
            }

            for (int i = 0; i < items.Length; i++)
            {
                int[] rest = items.Where((_, index) => index != i).ToArray();
                foreach (int[] tail in Permutations(rest))
                {
                    var result = new int[items.Length];
                    result[0] = items[i];
                    Array.Copy(tail, 0, result, 1, tail.Length);
                    yield return result;
                }
            }
        }

        private static void AssertSequence(IEnumerable<string> expected, IEnumerable<string> actual, string message)
        {
            var e = expected.ToArray();
            var a = actual.ToArray();
            Assert(e.SequenceEqual(a, StringComparer.Ordinal),
                $"{message} Expected [{string.Join(",", e)}], saw [{string.Join(",", a)}].");
        }

        private static void AssertEqual(string expected, string actual, string label)
        {
            Assert(string.Equals(expected, actual, StringComparison.Ordinal),
                $"{label} must be '{expected}', is '{actual}'.");
        }
    }
}
