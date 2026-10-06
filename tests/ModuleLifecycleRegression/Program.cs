using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Y4NGZCompany.Experience.Diagnostics;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Lifecycle;
using Y4NGZCore.Modules.Quota;

namespace ModuleLifecycleRegression
{
    /// <summary>
    /// #612 task 1.4. What the DLL split takes away and what has to replace it.
    ///
    /// <para>Three guarantees used to be free because there was one assembly, one host object
    /// and one <c>LateUpdate</c>: the six per-frame systems ran in a fixed order, the seven
    /// shutdowns ran in a fixed order, and the takeover's handoff flags were reachable from
    /// anywhere because everything was in the same assembly. After the split each of those is
    /// something a mechanism has to provide, and this suite is the mechanism's proof.</para>
    ///
    /// <para>The tests execute the real Core sources. Where a property cannot be executed
    /// off-engine — the Harmony owner ids, the log channels, the call sites that register into
    /// the pump — it is asserted against source text instead, and each such test says why.</para>
    /// </summary>
    internal static class Program
    {
        private static int _failures;
        private static int _passes;

        /// <summary>
        /// Matches a reference to <c>Y4NGZCompany.Plugin</c>'s internal members — bare or
        /// namespace-qualified.
        ///
        /// <para><b>One literal, two readers.</b> The live scan
        /// (<see cref="OnlyContractedNamesContractedsPluginType"/>) and its fixtures
        /// (<see cref="AssertPluginTypePatternMatchesWhatItClaimsTo"/>) must compile the same
        /// string. They were two independent literals until this was hoisted, which meant the
        /// fixtures validated a <em>copy</em>: editing the live pattern would have left a green
        /// fixture standing over it, attesting to behaviour the scan no longer had. That is the
        /// same false-confidence failure the pattern itself already had once — a check that
        /// reports success about the wrong thing — so it does not get to exist twice.</para>
        ///
        /// <para><b>Anchoring, and why it is not the obvious thing (#612 task 1.4, D1).</b> The
        /// first version was <c>(^|[^.\w])Plugin\.(Log|Instance|Guid)\b</c>. The <c>[^.\w]</c>
        /// was there to stop <c>BundyPlugin.Log</c> matching — and it does — but excluding a
        /// preceding <c>'.'</c> also excludes the fully-qualified form, so
        /// <c>Y4NGZCompany.Plugin.Instance</c> never matched at all. The check passed while five
        /// real cross-boundary references sat in the tree, four of them hard compile breaks.</para>
        ///
        /// <para>So: match when the prefix is start-of-input, a character that is neither word
        /// nor dot, or exactly the <c>Y4NGZCompany.</c> namespace qualifier. An identifier ending
        /// in "Plugin" (<c>BundyPlugin</c>, <c>ShipSystemsPlugin</c>,
        /// <c>MonitorTakeoverPlugin</c>) still cannot match: the character before <c>Plugin.</c>
        /// is then a word character, and the lookbehind for <c>Y4NGZCompany.</c> fails too.</para>
        /// </summary>
        private const string PluginTypeReferencePattern =
            @"(?:(?<![\w.])|(?<=\bY4NGZCompany\.))Plugin\.(?:Log|Instance|Guid)\b";

        private static int Main()
        {
            string root = FindRepositoryRoot();

            TickOrderIsTheDeclaredOrderNotTheRegistrationOrder();
            HandshakeTicksBeforeEveryFeature();
            WatchdogTicksLastWhicheverOrderFeaturesLoadIn();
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

            HandoffFlagsAreIndependentNotMutuallyExclusive();
            HandoffClearAllIsOnlyForTheAllThreeCallers();
            HandoffRaisesOnTransitionsOnly();
            HandoffNotificationCannotAbortTheRollover();

            EveryRealWriterRegistrationNamesAMethodThatExists(root);
            WriterRegistryIsIdempotentPerOwnerAndMethod();
            WriterRegistryDeliversLateRegistrationsToALiveSubscriber();
            WriterRegistryOrderOfRegistrationAndInitialiseIsIrrelevant();
            WriterRegistrationCannotFailAFeaturesStartup();
            SeatedStationThresholdAppliesOnlyToTheCompleteMask();
            SeatedStationMaskIsTheFourStationFlags(root);

            SaveKeysAreByteIdenticalToWhatShipped();
            HarmonyIdsAreThreeDistinctOwners();

            NoDependencyCycleAmongTheY4NGZPlugins(root);
            TheCycleDetectorItselfDetectsTheCycleThatShipped();
            WhitelistedExternalConstantsStillHoldForeignGuids(root);
            APluginComponentsOwnDestroyDoesNotTearDownALiveHost(root);
            AStrayTeardownStripsAnOwnerForTheRestOfTheProcessAndSaysNothing();

            HostPumpsTheRegistryAndNothingElse(root);
            EverySubscriberRegistersBeforeItsOwnEarlyReturn(root);
            LogChannelsNeverReturnNull(root);
            EveryRegistrationNamesItsOwner(root);
            EveryAssemblyOverrideNamesARealFile(root);
            NoFileNamesAnotherAssembliesBootstrap(root);
            OnlyContractedNamesContractedsPluginType(root);

            Console.WriteLine(_failures == 0
                ? $"ModuleLifecycleRegression: all {_passes} checks passed."
                : $"ModuleLifecycleRegression: FAILED {_failures} check(s), {_passes} passed.");
            return _failures == 0 ? 0 : 1;
        }

        // ---------------------------------------------------------------- the ordered pump

        /// <summary>
        /// The guarantee in one line: what runs first is decided by the order table, not by
        /// which plugin's Awake happened to reach the registry first. Registering in reverse
        /// is the strongest available statement of that — after the split, "reverse" is a
        /// realistic load order, not a contrived one.
        /// </summary>
        private static void TickOrderIsTheDeclaredOrderNotTheRegistrationOrder()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.LocalInputStateWatchdog, "watchdog", () => log.Add("watchdog"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.BundyForcedCriticalBackstop, "bundy", () => log.Add("bundy"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.GameplayUiVisibility, "ui", () => log.Add("ui"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.StorePurchaseNetwork, "store", () => log.Add("store"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression, "quota", () => log.Add("quota"));
            // #613 task 2.2: Core's own subscriber, registered LAST of all - the strongest form of
            // the guarantee, since it is the one that has to run FIRST.
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Core, ModuleTickOrder.ModuleHandshake, "handshake", () => log.Add("handshake"));

            ModuleTickRegistry.Tick();

            AssertSequence(
                new[] { "handshake", "quota", "store", "ship", "ui", "bundy", "watchdog" },
                log,
                "The pre-split host's documented order must survive registration in reverse.");
        }

        /// <summary>
        /// #613 task 2.2 (V2). The handshake's position is a <em>relative</em> guarantee, executed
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
                ("store", ModuleHarmonyIds.ShipSystems, ModuleTickOrder.StorePurchaseNetwork),
                ("ship", ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems),
                ("ui", ModuleHarmonyIds.Contracted, ModuleTickOrder.GameplayUiVisibility),
                ("bundy", ModuleHarmonyIds.Contracted, ModuleTickOrder.BundyForcedCriticalBackstop),
                ("watchdog", ModuleHarmonyIds.Contracted, ModuleTickOrder.LocalInputStateWatchdog),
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
        /// #453's requirement, stated on its own because it is the one entry whose position is
        /// a documented guarantee rather than a preference: the watchdog samples the local
        /// player's interact-gating flags, so a sample taken before another system's write this
        /// frame is a false positive in the exact report it exists to produce.
        /// </summary>
        private static void WatchdogTicksLastWhicheverOrderFeaturesLoadIn()
        {
            // Every permutation of "which feature registered first" that a mod folder can
            // produce. Six entries is 720 orders; a shuffle would prove less for no less work.
            string[] labels = { "quota", "store", "ship", "ui", "bundy", "watchdog" };
            int[] orders =
            {
                ModuleTickOrder.QuotaProgression,
                ModuleTickOrder.StorePurchaseNetwork,
                ModuleTickOrder.ShipSystems,
                ModuleTickOrder.GameplayUiVisibility,
                ModuleTickOrder.BundyForcedCriticalBackstop,
                ModuleTickOrder.LocalInputStateWatchdog,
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

                if (log.Count != labels.Length || log[log.Count - 1] != "watchdog")
                {
                    Fail("The input watchdog must tick last for every possible registration "
                         + $"order; it did not for [{string.Join(",", permutation)}] -> [{string.Join(",", log)}].");
                    return;
                }
            }

            Pass("The input watchdog ticks last for all 720 registration orders.");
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
        /// The pre-split <c>LateUpdate</c> called six methods in sequence with no try/catch, so
        /// an exception from any of them aborted the frame's pump and took every later system
        /// with it — including the watchdog, whose report is most wanted precisely when
        /// something upstream is throwing.
        /// </summary>
        /// <summary>
        /// #613 task 2.1: the registry runs at most once per frame however many hosts pump it.
        ///
        /// <para>This is the guarantee that made the Ship Systems split safe. Every host pumps
        /// the WHOLE registry, not just its own owner's subscribers, because the
        /// <see cref="ModuleTickOrder"/> sequence has to hold across all of them and per-owner
        /// pumping would hand that ordering to Unity's script execution order. The cost of that
        /// choice is that N hosts would otherwise run every subscriber N times a frame — the
        /// quota tick, the ship-systems tick and the input watchdog's sample all doubled, with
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
        /// #613 task 2.1 (V2): tearing an owner down removes its subscribers, so a surviving
        /// host stops ticking them.
        ///
        /// <para>Latching alone was enough while one host owned all three assemblies — the whole
        /// process was going down, so nothing pumped the registry again. With a host per plugin
        /// it is not. The Ship Systems host can be destroyed while Contracted's lives; this
        /// project has already seen a host destroyed mid-session once, by another mod's
        /// <c>GameObject.Find</c> cleanup (#393). Without removal the survivor's pump would keep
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
            Assert(ModuleTickRegistry.TickCount == 1,
                $"The torn-down owner's tick entry must be removed, not merely skipped; "
                + $"{ModuleTickRegistry.TickCount} remain.");
            Assert(ModuleTickRegistry.TeardownCount == 0,
                $"The torn-down owner's teardown entry must be removed too; "
                + $"{ModuleTickRegistry.TeardownCount} remain.");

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
        /// #613 task 2.1 (V2), the stated semantics for the other half: an owner that has torn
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
            Assert(ModuleTickRegistry.TickCount == 0,
                $"A refused registration must not be stored; {ModuleTickRegistry.TickCount} present.");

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

        private static void AThrowingSubscriberNeverSkipsTheOnesAfterIt()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.QuotaProgression, "quota", () => log.Add("quota"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.ShipSystems, "ship",
                () => throw new InvalidOperationException("ship systems is having a day"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Contracted, ModuleTickOrder.LocalInputStateWatchdog, "watchdog", () => log.Add("watchdog"));

            int ran = ModuleTickRegistry.Tick();

            AssertSequence(new[] { "quota", "watchdog" }, log,
                "A throwing subscriber must not skip the subscribers after it.");
            Assert(ran == 2, $"Tick must report 2 clean subscribers, reported {ran}.");
            Assert(ModuleTickRegistry.Faults().Count == 1,
                "The throwing subscriber must be recorded exactly once.");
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
            ModuleTickRegistry.WarningSink = warnings.Add;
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
        /// The shutdown latch: the host's OnDestroy and the plugin's safety-net OnDestroy can
        /// both fire, and the second must be a no-op. That was true before this change (one
        /// static bool) and has to stay true now that the sequence lives in a registry.
        /// </summary>
        private static void TeardownRunsInOrderAndExactlyOnce()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.LocalInputStateWatchdog, "watchdog", () => log.Add("watchdog"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.GameplayUiVisibility, "ui", () => log.Add("ui"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.Terminal, "terminal", () => log.Add("terminal"));

            Assert(!ModuleTickRegistry.HasTornDown, "The latch must start clear.");
            int ran = ModuleTickRegistry.RunTeardown();

            AssertSequence(new[] { "ship", "terminal", "ui", "watchdog" }, log,
                "Teardown must run in the declared order.");
            Assert(ran == 4, $"RunTeardown must report 4, reported {ran}.");
            Assert(ModuleTickRegistry.HasTornDown, "The latch must be set after the first run.");

            Assert(ModuleTickRegistry.RunTeardown() == 0, "A second teardown must be a no-op.");
            Assert(log.Count == 4, "A second teardown must not re-run any subscriber.");
        }

        /// <summary>
        /// The one deliberate behaviour change in this task. The pre-split block put all seven
        /// shutdowns inside a single try/catch, so the first one that threw skipped the rest.
        /// Inside one assembly that is tolerable; across three plugins it means one plugin's
        /// faulty shutdown silently strands another's, so each subscriber is isolated now.
        /// </summary>
        private static void TeardownIsolatesEachSubscriber()
        {
            Fresh();
            var log = new List<string>();

            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.ShipSystems, "ship",
                () => throw new InvalidOperationException("shutdown fault"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Contracted, ModuleTeardownOrder.LocalInputStateWatchdog, "watchdog", () => log.Add("watchdog"));

            int ran = ModuleTickRegistry.RunTeardown();

            AssertSequence(new[] { "watchdog" }, log,
                "A throwing shutdown must not skip the shutdowns after it.");
            Assert(ran == 1, $"RunTeardown must report 1 clean subscriber, reported {ran}.");
        }

        /// <summary>
        /// The post-split property, and the one a process-wide latch silently breaks.
        ///
        /// <para>After the split there are three plugins, three host GameObjects and three
        /// <c>OnDestroy</c>s. A host that dies must tear down <em>its own</em> modules and leave
        /// the other two plugins — still loaded, still ticking — completely alone. With a single
        /// static latch the first host to die would run all three plugins' shutdowns and then
        /// set the latch, so the other two hosts' <c>OnDestroy</c> would find it already set and
        /// do nothing at all. That is two bugs in one line and neither of them logs anything.
        /// </para>
        ///
        /// <para>Not reachable in the monolith, where one host names all three owners in one
        /// call. Pinned now because the code that has to be right is the code being written
        /// now, and there will be no monolith to test it in later.</para>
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
        /// The monolith's call: one host owns all three assemblies. Naming no owner means every
        /// owner, which is what keeps today's behaviour identical to the single-latch version —
        /// the split is then a matter of deleting two arguments from one call site.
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
                ModuleHarmonyIds.Contracted, ModuleTeardownOrder.LocalInputStateWatchdog, "watchdog", () => log.Add("watchdog"));

            int ran = ModuleTickRegistry.RunTeardown();

            AssertSequence(new[] { "ship", "takeover", "watchdog" }, log,
                "Naming no owner must run every owner, in the declared order across all of them.");
            Assert(ran == 3, $"RunTeardown() must report 3, reported {ran}.");
            Assert(ModuleTickRegistry.RunTeardown() == 0, "A second whole-set teardown must be a no-op.");
        }

        // ------------------------------------------------------- the takeover handoff state

        /// <summary>
        /// Three independent bools, not an enum. The writers keep them mutually exclusive by
        /// hand, and the obvious tidy-up to one enum is wrong here: a writer clears one flag at
        /// points where another may legitimately be set, and an enum's clear would wipe it — the
        /// quota ending removed in #713 did exactly that at two of its clear sites. This pins the
        /// independence so a future tidy-up has to argue with a test rather than with a comment.
        /// </summary>
        private static void HandoffFlagsAreIndependentNotMutuallyExclusive()
        {
            QuotaTakeoverHandoff.ResetForTests();

            QuotaTakeoverHandoff.QuotaJustCompleted = true;
            QuotaTakeoverHandoff.MaskManPending = true;
            Assert(QuotaTakeoverHandoff.QuotaJustCompleted && QuotaTakeoverHandoff.MaskManPending,
                "Setting one flag must not clear another.");

            QuotaTakeoverHandoff.FinalEndingPending = false;
            Assert(QuotaTakeoverHandoff.QuotaJustCompleted && QuotaTakeoverHandoff.MaskManPending,
                "Clearing an unset flag must not disturb the set ones.");

            Assert(QuotaTakeoverHandoff.AnyPending, "AnyPending must be true while any flag is set.");
            QuotaTakeoverHandoff.QuotaJustCompleted = false;
            QuotaTakeoverHandoff.MaskManPending = false;
            Assert(!QuotaTakeoverHandoff.AnyPending, "AnyPending must be false once every flag is clear.");
        }

        private static void HandoffClearAllIsOnlyForTheAllThreeCallers()
        {
            QuotaTakeoverHandoff.ResetForTests();
            QuotaTakeoverHandoff.QuotaJustCompleted = true;
            QuotaTakeoverHandoff.MaskManPending = true;
            QuotaTakeoverHandoff.FinalEndingPending = true;

            QuotaTakeoverHandoff.ClearAll();

            Assert(!QuotaTakeoverHandoff.AnyPending, "ClearAll must clear all three.");
        }

        /// <summary>
        /// Edge-triggered, not level-triggered. A consumer that reacts to the handoff must not
        /// be woken by a write that changed nothing — the rollover hooks assign these flags
        /// repeatedly with the value they already hold.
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
        /// The flags are written from inside a Harmony postfix on a vanilla quota method. A
        /// subscriber that throws must not unwind into that postfix — a notification cannot be
        /// allowed to break the rollover it is reporting.
        /// </summary>
        private static void HandoffNotificationCannotAbortTheRollover()
        {
            QuotaTakeoverHandoff.ResetForTests();
            QuotaTakeoverHandoff.Changed += () => throw new InvalidOperationException("subscriber fault");

            try
            {
                QuotaTakeoverHandoff.QuotaJustCompleted = true;
                Assert(QuotaTakeoverHandoff.QuotaJustCompleted,
                    "The write must still have landed despite the throwing subscriber.");
            }
            catch (Exception ex)
            {
                Fail($"A handoff subscriber's exception escaped into the writer: {ex.Message}.");
            }
            finally
            {
                QuotaTakeoverHandoff.ResetForTests();
            }
        }

        // --------------------------------------------------- the watchdog writer registry

        /// <summary>
        /// The six real writer registrations, checked against the real types they name.
        ///
        /// <para><b>Why this exists.</b> Every other test in this file exercises the registry
        /// against synthetic targets, and every one of them passed while two of the six real
        /// registrations were registering a method called <c>"Contracts"</c> and one called
        /// <c>"Bundy"</c>. <c>InputWatchdogWriterRegistry</c> briefly had two three-argument
        /// overloads — <c>(Type, methodName, featureLabel)</c> and the expanded
        /// <c>params</c> form <c>(Type, featureLabel, methodNames)</c> — and C# prefers a normal
        /// form over an expanded one, so every three-argument call bound to the wrong one with
        /// its arguments transposed. The registry accepted the target, the watchdog failed to
        /// resolve it, and #453 lost <c>PestControlLeverPlayerAnimation.Release</c> and
        /// <c>BundyVictimInteractionsBridge.ClearVictimSpecialAnimationForDeath</c> from its
        /// attribution with nothing but one Debug line to show for it.</para>
        ///
        /// <para>The lesson generalises: a registry whose entries are strings resolved at
        /// runtime cannot be proven correct by testing the registry. Only the call sites can be
        /// wrong, so the call sites are what this reads.</para>
        ///
        /// <para><b>Source text, not reflection.</b> Reflecting over the real types would need
        /// <c>Y4NGZCompany.dll</c> loaded, which needs Unity and BepInEx, which this harness
        /// deliberately does not have — that is what lets it execute the real Core sources. So
        /// the check parses each call site, finds the file(s) declaring the named type
        /// (<c>partial</c>-safe), and requires a method declaration for every name. That is
        /// exactly strong enough: there is no <c>Contracts(</c> method on
        /// <c>PestControlLeverPlayerAnimation</c>, so the bug this guards fails it.</para>
        /// </summary>
        private static void EveryRealWriterRegistrationNamesAMethodThatExists(string root)
        {
            // #612 task 1.4 (R1): the whole of src/, not just Y4NGZCompany. LethalCCTV,
            // Y4NGZBloodFX and Y4NGZAtmosphere are sibling projects that can call this registry
            // too; scoping the scan to one project would let a registration in any of them go
            // unchecked while the count assertion below stayed green — a green count over the
            // wrong set of files is worse than no count at all.
            string srcRoot = Path.Combine(root, "src");
            string[] allSources = Directory.GetFiles(srcRoot, "*.cs", SearchOption.AllDirectories);
            var registrations = new List<(string File, string Type, string Label, List<string> Methods)>();

            foreach (string file in allSources)
            {
                string text = File.ReadAllText(file);
                int index = 0;
                while ((index = text.IndexOf("InputWatchdogWriterRegistry.Register(", index, StringComparison.Ordinal)) >= 0)
                {
                    int open = text.IndexOf('(', index);
                    int close = text.IndexOf(");", open, StringComparison.Ordinal);
                    if (close < 0)
                        break;

                    string arguments = text.Substring(open + 1, close - open - 1);
                    index = close;

                    string type = ExtractTypeofArgument(arguments);
                    List<string> literals = ExtractStringLiterals(arguments);
                    if (type == null || literals.Count < 2)
                    {
                        Fail($"{Relative(root, file)}: could not parse a writer registration. "
                             + "The call must be Register(typeof(T), \"<feature label>\", \"<method>\", ...).");
                        continue;
                    }

                    // Argument order is the whole point: label first, then method names.
                    registrations.Add((file, type, literals[0], literals.Skip(1).ToList()));
                }
            }

            // Four call sites, six pairs: ContractsBootstrap (1 method), BundyBootstrap (1 + 3),
            // ShipSystemsPlugin (1).
            Assert(registrations.Count == 4,
                $"Expected 4 writer-registration call sites (Contracts, Bundy x2, Ship Systems); "
                + $"found {registrations.Count}. If a feature added one, add it to this count "
                + "deliberately — an unreviewed registration is an unreviewed Harmony patch.");

            int pairs = 0;
            foreach ((string file, string type, string label, List<string> methods) in registrations)
            {
                // Also the whole of src/: a registered type may live in a sibling project.
                string[] declaringFiles = allSources
                    .Where(candidate => System.Text.RegularExpressions.Regex.IsMatch(
                        File.ReadAllText(candidate), @"\bclass\s+" + System.Text.RegularExpressions.Regex.Escape(type) + @"\b"))
                    .ToArray();

                if (declaringFiles.Length == 0)
                {
                    Fail($"{Relative(root, file)}: registers writers on '{type}', which no file declares.");
                    continue;
                }

                string declaringText = string.Join("\n", declaringFiles.Select(File.ReadAllText));

                // A feature label is prose ("Ship Systems" is not even an identifier). Requiring
                // it NOT to be a method is what states the argument order as a testable fact.
                Assert(!DeclaresMethod(declaringText, label),
                    $"{Relative(root, file)}: '{label}' is passed as the feature label but is also "
                    + $"a method on {type}. The arguments are almost certainly transposed.");

                foreach (string method in methods)
                {
                    if (DeclaresMethod(declaringText, method))
                    {
                        pairs++;
                        continue;
                    }

                    Fail($"{Relative(root, file)}: registers {type}.{method} as an input-flag "
                         + $"writer, but {type} declares no such method. The watchdog will fail "
                         + "to resolve it and degrade to a Debug line — a silently lost #453 hook.");
                }
            }

            Assert(pairs == 6,
                $"All 6 real (type, method) writer pairs must resolve; {pairs} did.");
        }

        /// <summary>
        /// A method declaration for <paramref name="name"/>: an accessibility keyword, then
        /// anything that is not an <c>=</c> (which would make it a field or property
        /// initialiser), then the name and an open paren.
        /// </summary>
        private static bool DeclaresMethod(string source, string name)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(
                source,
                @"^\s*(?:private|internal|public|protected)[^=\n]*\b"
                + System.Text.RegularExpressions.Regex.Escape(name) + @"\s*\(",
                System.Text.RegularExpressions.RegexOptions.Multiline);
        }

        private static string ExtractTypeofArgument(string arguments)
        {
            var match = System.Text.RegularExpressions.Regex.Match(arguments, @"typeof\(([^)]+)\)");
            if (!match.Success)
                return null;

            string full = match.Groups[1].Value.Trim();
            int lastDot = full.LastIndexOf('.');
            return lastDot >= 0 ? full.Substring(lastDot + 1) : full;
        }

        private static List<string> ExtractStringLiterals(string arguments)
        {
            var literals = new List<string>();
            foreach (System.Text.RegularExpressions.Match match in
                     System.Text.RegularExpressions.Regex.Matches(arguments, "\"([^\"]*)\""))
            {
                literals.Add(match.Groups[1].Value);
            }

            return literals;
        }

        private static void WriterRegistryIsIdempotentPerOwnerAndMethod()
        {
            InputWatchdogWriterRegistry.ResetForTests();

            Assert(InputWatchdogWriterRegistry.Register(typeof(Program), "test", "Main") == 1,
                "A new target must be accepted.");
            Assert(InputWatchdogWriterRegistry.Register(typeof(Program), "test", "Main") == 0,
                "The same target must be refused the second time — a double registration is a "
                + "double Harmony patch on the same method.");
            Assert(InputWatchdogWriterRegistry.Register(typeof(Program), "test", "Fail") == 1,
                "A different method on the same owner is a different target.");
            Assert(InputWatchdogWriterRegistry.Targets.Count == 2,
                $"Expected 2 accepted targets, saw {InputWatchdogWriterRegistry.Targets.Count}.");

            Assert(InputWatchdogWriterRegistry.Register(null, "test", "Main") == 0,
                "A null owner must be refused, not stored for a later NullReferenceException.");
            Assert(InputWatchdogWriterRegistry.Register(typeof(Program), "test", "  ") == 0,
                "A blank method name must be refused.");

            InputWatchdogWriterRegistry.ResetForTests();
        }

        private static void WriterRegistryDeliversLateRegistrationsToALiveSubscriber()
        {
            InputWatchdogWriterRegistry.ResetForTests();
            var seen = new List<string>();
            InputWatchdogWriterRegistry.TargetRegistered += t => seen.Add(t.MethodName);

            InputWatchdogWriterRegistry.Register(typeof(Program), "late", "Main");

            AssertSequence(new[] { "Main" }, seen,
                "A registration arriving after the watchdog went live must reach it immediately, "
                + "not wait for a restart.");

            InputWatchdogWriterRegistry.ResetForTests();
        }

        /// <summary>
        /// The watchdog initialises ahead of every module on purpose, so in practice every
        /// feature registers after it. This proves the opposite order works too — which is what
        /// a registry has to guarantee once three plugins have three independent Awakes.
        /// </summary>
        private static void WriterRegistryOrderOfRegistrationAndInitialiseIsIrrelevant()
        {
            // Features register first, watchdog drains afterwards.
            InputWatchdogWriterRegistry.ResetForTests();
            InputWatchdogWriterRegistry.Register(typeof(Program), "early", "Main");
            InputWatchdogWriterRegistry.Register(typeof(Program), "early", "Fail");
            var drained = InputWatchdogWriterRegistry.Targets.Select(t => t.MethodName).ToList();

            // Watchdog subscribes first, features register afterwards.
            InputWatchdogWriterRegistry.ResetForTests();
            var streamed = new List<string>();
            InputWatchdogWriterRegistry.TargetRegistered += t => streamed.Add(t.MethodName);
            InputWatchdogWriterRegistry.Register(typeof(Program), "late", "Main");
            InputWatchdogWriterRegistry.Register(typeof(Program), "late", "Fail");

            AssertSequence(drained, streamed,
                "Draining what accumulated and streaming what arrives must produce the same set "
                + "of hooks, in the same order.");

            InputWatchdogWriterRegistry.ResetForTests();
        }

        /// <summary>
        /// Registration happens from a feature's Awake. A diagnostic that can throw there can
        /// fail the load of the feature it exists to observe.
        /// </summary>
        private static void WriterRegistrationCannotFailAFeaturesStartup()
        {
            InputWatchdogWriterRegistry.ResetForTests();
            InputWatchdogWriterRegistry.TargetRegistered += _ => throw new InvalidOperationException("watchdog fault");

            try
            {
                Assert(InputWatchdogWriterRegistry.Register(typeof(Program), "test", "Main") == 1,
                    "A registration must still be accepted when the subscriber throws.");
            }
            catch (Exception ex)
            {
                Fail($"A watchdog subscriber's exception escaped into a feature's startup: {ex.Message}.");
            }
            finally
            {
                InputWatchdogWriterRegistry.ResetForTests();
            }
        }

        /// <summary>
        /// #1087. A seated operator station (the CCTV monitor desk) holds four input flags
        /// together for the length of the session — 234s in the 2026-09-16 playtest log — which
        /// the flat 3s threshold reported as a stuck-flag episode every time. The long threshold
        /// is the whole mask's, never one flag's: the defect worth reporting is exactly the case
        /// where the station releases three of the four and leaves one asserted.
        ///
        /// <para>The watchdog itself reads <c>PlayerControllerB</c> and binds a BepInEx config, so
        /// it cannot be linked here; the decision it makes was split into
        /// <see cref="LocalInputStuckThreshold"/>, which is plain arithmetic, and that is what
        /// this executes. Which four flags form the mask is pinned separately by
        /// <see cref="SeatedStationMaskIsTheFourStationFlags"/>.</para>
        /// </summary>
        private static void SeatedStationThresholdAppliesOnlyToTheCompleteMask()
        {
            const int inSpecialInteractAnimation = 1 << 0;
            const int isGrabbingObjectAnimation = 1 << 2;
            const int disableInteract = 1 << 3;
            const int disableMoveInput = 1 << 4;
            const int disableLookInput = 1 << 5;
            const int seated = inSpecialInteractAnimation | disableInteract | disableMoveInput | disableLookInput;
            const float never = float.PositiveInfinity;

            Assert(LocalInputStuckThreshold.IsSeatedStationMask(seated, seated),
                "All four station flags asserted is the seated mask.");
            Assert(LocalInputStuckThreshold.IsSeatedStationMask(seated | isGrabbingObjectAnimation, seated),
                "Extra flags alongside the four do not stop it being the seated mask.");
            Assert(!LocalInputStuckThreshold.IsSeatedStationMask(seated & ~disableMoveInput, seated),
                "Three of the four flags is not the seated mask.");
            Assert(!LocalInputStuckThreshold.IsSeatedStationMask(0, seated),
                "No flags asserted is not the seated mask.");

            // The 234s session: silent, because all four are held together.
            Assert(!LocalInputStuckThreshold.IsStuck(true, true, 234f, never),
                "A station flag held 234s inside the complete mask must not be reported.");
            Assert(LocalInputStuckThreshold.IsStuck(true, true, 601f, never),
                "A station session past the long threshold is still eventually reported.");

            // A flag that is not part of the mask keeps the 3s threshold even mid-session, so a
            // genuine fault during a station session is still caught in three seconds.
            Assert(LocalInputStuckThreshold.IsStuck(false, true, 5f, never),
                "A non-station flag stuck during a station session keeps the 3s threshold.");
            Assert(!LocalInputStuckThreshold.IsStuck(false, true, 2f, never),
                "A non-station flag under 3s is not stuck.");

            // The leak: the mask drops to one flag whose own hold timer still points at the top
            // of the session. It must report 3s after the DROP — not instantly on the drop frame
            // (the four flags need not clear in one frame) and not 600s after the session began.
            Assert(!LocalInputStuckThreshold.IsStuck(true, false, 234.02f, 0.02f),
                "A flag left asserted on the drop frame must not report instantly.");
            Assert(!LocalInputStuckThreshold.IsStuck(true, false, 236.9f, 2.9f),
                "The leaked flag is still inside its 3s grace 2.9s after the mask dropped.");
            Assert(LocalInputStuckThreshold.IsStuck(true, false, 237.1f, 3.1f),
                "The leaked flag reports 3s after the mask dropped, not 600s after it was set.");

            // No station session behind it at all: the ordinary 3s threshold, unchanged.
            Assert(LocalInputStuckThreshold.IsStuck(true, false, 3.1f, never),
                "A station flag stuck with no station session behind it keeps the 3s threshold.");
            Assert(!LocalInputStuckThreshold.IsStuck(true, false, 2.9f, never),
                "A station flag under 3s with no station session behind it is not stuck.");
        }

        /// <summary>
        /// The mask membership itself, as source text: the threshold helper is handed a mask, so
        /// executing it proves the rule but not which four flags it applies to. A fifth flag
        /// added here would silently extend the 600s window over something no station holds.
        /// </summary>
        private static void SeatedStationMaskIsTheFourStationFlags(string root)
        {
            string source = Read(root, "src", "Y4NGZCompany", "Experience", "Diagnostics", "LocalInputStateWatchdog.cs");
            string declaration = Between(source, "private const int SeatedStationMask =", ";");

            string[] expected =
            {
                "FlagInSpecialInteractAnimation",
                "FlagDisableInteract",
                "FlagDisableMoveInput",
                "FlagDisableLookInput",
            };
            foreach (string flag in expected)
            {
                Assert(declaration.Contains(flag, StringComparison.Ordinal),
                    $"The seated-station mask must include {flag}.");
            }

            Assert(CountOccurrences(declaration, "1 <<") == expected.Length,
                $"The seated-station mask must be exactly {expected.Length} flags; the long "
                + "threshold is only defensible for the set a station actually holds.");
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
            AssertEqual("com.y4ngz.company.terminalupgrades", ModuleHarmonyIds.TerminalUpgrades, "Terminal + Upgrades' plugin GUID (#666)");
            AssertEqual("com.y4ngz.company.monitortakeover", ModuleHarmonyIds.MonitorTakeover, "Monitor Takeover's plugin GUID");
            AssertEqual("com.y4ngz.company.bundy", ModuleHarmonyIds.BundyPlugin, "Bundy's second BepInPlugin GUID");

            string[] harmonyOwners =
            {
                ModuleHarmonyIds.Contracted,
                ModuleHarmonyIds.ShipSystems,
                ModuleHarmonyIds.TerminalUpgrades,
                ModuleHarmonyIds.MonitorTakeover,
            };

            Assert(harmonyOwners.Distinct(StringComparer.Ordinal).Count() == harmonyOwners.Length,
                "The four Harmony owner ids must be distinct. Sharing one means UnpatchSelf() "
                + "in any DLL unpatches the others — the failure this table exists to stop.");
        }

        // ---------------------------------------------------------------- source invariants

        /// <summary>
        /// The host must pump the registry and nothing else. A stray direct call left beside it
        /// would run that system twice a frame, or once in the wrong place, and the executed
        /// tests above cannot see a call site they were never told about.
        /// </summary>
        // ------------------------------------------------- the chainloader dependency graph

        /// <summary>
        /// Every plugin this repository ships, each paired with the GUID it declares.
        ///
        /// <para>All seven, not just the ones the split created. Contracted soft-depends on
        /// <c>com.y4ngz.atmosphere</c> and <c>com.y4ngz.bloodfx</c> (Plugin.cs), so either of them
        /// gaining an edge back to Contracted is a two-node cycle of exactly the shape that
        /// bricked the profile — and a graph that does not contain those nodes cannot see it.</para>
        ///
        /// <para><b>This table does not auto-discover (#614 task 3.1).</b> A new plugin source that
        /// is not listed here contributes no node and no edges, so every dependency it declares is
        /// invisible to <see cref="FindCycle"/> and the suite goes on reporting success over an
        /// incomplete graph — the same false-confidence shape as the pattern bug above. Monitor
        /// Takeover's entry was added with the plugin, in the same change.</para>
        /// </summary>
        private static readonly (string Guid, string[] Path)[] Y4NGZPluginSources =
        {
            (ModuleHarmonyIds.Core, new[] { "src", "Y4NGZCore", "CorePlugin.cs" }),
            (ModuleHarmonyIds.Contracted, new[] { "src", "Y4NGZCompany", "Plugin.cs" }),
            (ModuleHarmonyIds.ShipSystems, new[] { "src", "Y4NGZShipSystems", "ShipSystems", "ShipSystemsPlugin.cs" }),
            (ModuleHarmonyIds.TerminalUpgrades, new[] { "src", "Y4NGZTerminalUpgrades", "TerminalUpgrades", "TerminalUpgradesPlugin.cs" }),
            (ModuleHarmonyIds.MonitorTakeover, new[] { "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "MonitorTakeoverPlugin.cs" }),
            (LethalCctvGuid, new[] { "src", "LethalCCTV", "LethalCCTVPlugin.cs" }),
            (AtmosphereGuid, new[] { "src", "Y4NGZAtmosphere", "AtmospherePlugin.cs" }),
            (BloodFxGuid, new[] { "src", "Y4NGZBloodFX", "BloodFXPlugin.cs" }),
        };

        /// <summary>
        /// The three shipped GUIDs that are not in <see cref="ModuleHarmonyIds"/>. They are
        /// declared on their own plugin types, and those assemblies cannot be referenced from here
        /// (they need Unity and BepInEx), so the literals are duplicated deliberately — and
        /// <see cref="NoDependencyCycleAmongTheY4NGZPlugins"/> asserts each source still declares
        /// its literal, so a rename cannot leave these strings quietly pointing at nothing.
        /// </summary>
        private const string LethalCctvGuid = "com.y4ngz.company.lethalcctv";

        private const string AtmosphereGuid = "com.y4ngz.atmosphere";

        private const string BloodFxGuid = "com.y4ngz.bloodfx";

        /// <summary>
        /// Marker for a <c>BepInDependency</c> argument that resolves to a GUID belonging to
        /// somebody else's mod. Whitelisted by name in <see cref="ResolveGuidExpression"/> and
        /// then dropped: a third-party mod's own dependency list is not readable from here, so it
        /// is a leaf. Distinct from <c>null</c>, which means "nobody has said what this is" and
        /// is a failure.
        /// </summary>
        private const string ExternalGuid = "<external>";

        /// <summary>
        /// <b>No cycle among our own plugin GUIDs. Ever.</b>
        ///
        /// <para><b>What this pins, and what it cost.</b> #613 shipped
        /// <c>[BepInDependency("com.y4ngz.company", SoftDependency)]</c> on
        /// <c>ShipSystemsPlugin</c> while <c>Y4NGZCompany.Plugin</c> already declared the
        /// mirror-image soft dependency on Ship Systems. BepInEx 5 counts SOFT dependencies as
        /// edges in <c>Chainloader.Start</c>'s topological sort — they are not "hints" — so the
        /// pair is a two-node cycle, and the chainloader does not skip it or degrade: it throws
        /// and loads NOTHING. The shipped profile logged
        /// <c>"Cyclic Dependency: com.y4ngz.company.shipsystems / com.y4ngz.company /
        /// com.y4ngz.betterarmory"</c> and zero of its 121 plugins started.</para>
        ///
        /// <para><b>Why a test and not a comment.</b> Both attributes read as obviously correct in
        /// isolation — each says "load the other one first if it is there" — and neither file can
        /// see the other. Only a check that reads all four plugin sources at once can see the
        /// cycle, which is exactly the property that made it ship.</para>
        ///
        /// <para><b>Restricted to our four GUIDs on purpose.</b> A third-party mod's dependency
        /// list is not ours to audit and is not readable from here; BetterArmory appears in the
        /// message above only because it sat on the DFS stack. The cycle was ours.</para>
        ///
        /// <para>Source text, not reflection: loading these assemblies needs Unity and BepInEx.</para>
        /// </summary>
        private static void NoDependencyCycleAmongTheY4NGZPlugins(string root)
        {
            var edges = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var declared = new HashSet<string>(StringComparer.Ordinal);

            foreach ((string guid, string[] path) in Y4NGZPluginSources)
            {
                string file = Path.Combine(new[] { root }.Concat(path).ToArray());
                if (!File.Exists(file))
                {
                    Fail($"{string.Join("/", path)}: expected a Y4NGZ plugin source there; the "
                         + "dependency-cycle check cannot run over a file it cannot find.");
                    continue;
                }

                string text = File.ReadAllText(file);
                declared.Add(guid);

                // The declaring file must actually declare the GUID this table pairs it with,
                // otherwise a rename would silently empty the graph and leave a green check.
                Assert(text.Contains("[BepInPlugin(", StringComparison.Ordinal),
                    $"{string.Join("/", path)}: no [BepInPlugin] attribute — is this still a plugin source?");
                Assert(DeclaresGuid(text, guid),
                    $"{string.Join("/", path)}: does not declare the GUID '{guid}' this check pairs "
                    + "it with. Update Y4NGZPluginSources deliberately.");

                edges[guid] = ParseBepInDependencyGuids(text, out List<string> unresolvable);

                // A dependency argument nobody has classified is a hole in the graph, and a hole
                // in the graph is a cycle this check cannot see. Dropping it silently was the
                // original shape of this parser and it would have hidden, for example, a future
                // `[BepInDependency(SomeContractedConstant)]` on Ship Systems.
                foreach (string expression in unresolvable)
                {
                    Fail($"unresolvable BepInDependency argument '{expression}' in "
                         + $"{string.Join("/", path)} — add a deliberate resolution to "
                         + "ResolveGuidExpression (a Y4NGZ GUID constant, or ExternalGuid if it "
                         + "names another author's mod). It may not be dropped: an unclassified "
                         + "edge is an invisible cycle.");
                }
            }

            // Only edges between plugins we ship; a third-party GUID is a leaf we cannot follow.
            foreach (string owner in edges.Keys.ToList())
                edges[owner] = edges[owner].Where(declared.Contains).Distinct(StringComparer.Ordinal).ToList();

            List<string> cycle = FindCycle(edges);
            Assert(cycle == null,
                cycle == null
                    ? "No cycle."
                    : "A BepInDependency cycle among the Y4NGZ plugin GUIDs is declared: "
                      + string.Join(" -> ", cycle)
                      + ". BepInEx 5 counts soft dependencies in Chainloader.Start's topological "
                      + "sort, so this does not degrade — it throws and NO plugin in the profile "
                      + "loads. Delete one of the edges; see the note on ShipSystemsPlugin.");

            // The pair that shipped, named explicitly, so the diff that reintroduces it fails with
            // the reason rather than only with the generic cycle message.
            Assert(!edges[ModuleHarmonyIds.ShipSystems].Contains(ModuleHarmonyIds.Contracted),
                "ShipSystemsPlugin must not depend on com.y4ngz.company: Contracted already "
                + "declares the reverse edge, and the pair bricked every full-stack profile. Ship "
                + "Systems needs nothing from Contracted at load — it reads the theme through "
                + "Y4NGZCore's UiThemeState, which has a documented default, and its first monitor "
                + "draw is in-lobby.");

            // #614 task 3.1: the same statement for the plugin added by this task, named
            // explicitly for the same reason. Contracted already declares an edge to Ship Systems,
            // and CCTV declares one to Contracted, so a Takeover edge into either of them would put
            // this plugin one mirror-edge away from the two-node cycle that shipped. Nothing in
            // Monitor Takeover's Awake reads anything either plugin publishes: it touches Y4NGZCore
            // state and its own types only.
            Assert(!edges[ModuleHarmonyIds.MonitorTakeover].Contains(ModuleHarmonyIds.Contracted)
                   && !edges[ModuleHarmonyIds.MonitorTakeover].Contains(ModuleHarmonyIds.ShipSystems),
                "MonitorTakeoverPlugin must depend on neither com.y4ngz.company nor "
                + "com.y4ngz.company.shipsystems. Its whole Awake works against Y4NGZCore — the "
                + "log channels, the tick registry, the handshake, the reward/unlock/route provider "
                + "registries and the monitor arbiter — all of which Core provides with documented "
                + "defaults when a feature plugin is absent. Its declared edge set is Core, and "
                + "Core only.");

            // And the acceptance criterion of the task, as a graph statement: Core plus Monitor
            // Takeover alone must be a loadable profile. That is true exactly when Monitor
            // Takeover's transitive closure over our own GUIDs is {Core}.
            AssertSequence(new[] { ModuleHarmonyIds.Core }, edges[ModuleHarmonyIds.MonitorTakeover],
                "Monitor Takeover plus Core must load with neither Contracted nor Ship Systems "
                + "installed, so Core must be the ONLY Y4NGZ GUID it declares an edge to.");
        }

        /// <summary>
        /// A detector that never fires is a comment. This runs
        /// <see cref="FindCycle"/> over the exact graph that shipped and requires a hit, then over
        /// the graph as it stands after the fix and requires none.
        /// </summary>
        private static void TheCycleDetectorItselfDetectsTheCycleThatShipped()
        {
            var broken = new Dictionary<string, List<string>>(StringComparer.Ordinal)
            {
                [ModuleHarmonyIds.Core] = new List<string>(),
                [ModuleHarmonyIds.Contracted] = new List<string> { ModuleHarmonyIds.Core, ModuleHarmonyIds.ShipSystems },
                [ModuleHarmonyIds.ShipSystems] = new List<string> { ModuleHarmonyIds.Core, ModuleHarmonyIds.Contracted },
                [LethalCctvGuid] = new List<string> { ModuleHarmonyIds.Core, ModuleHarmonyIds.Contracted },
            };
            Assert(FindCycle(broken) != null,
                "The cycle detector must detect the two-node cycle that actually shipped; a "
                + "detector that cannot is worse than none.");

            var fixedGraph = new Dictionary<string, List<string>>(StringComparer.Ordinal)
            {
                [ModuleHarmonyIds.Core] = new List<string>(),
                [ModuleHarmonyIds.Contracted] = new List<string> { ModuleHarmonyIds.Core, ModuleHarmonyIds.ShipSystems },
                [ModuleHarmonyIds.ShipSystems] = new List<string> { ModuleHarmonyIds.Core },
                [LethalCctvGuid] = new List<string> { ModuleHarmonyIds.Core, ModuleHarmonyIds.Contracted },
            };
            Assert(FindCycle(fixedGraph) == null,
                "The declared graph with only Contracted's edge is acyclic: "
                + "Core -> Ship Systems -> Contracted -> CCTV.");

            // A self-edge is still a cycle, and is the cheapest way to get one by accident.
            Assert(FindCycle(new Dictionary<string, List<string>>(StringComparer.Ordinal)
            {
                [ModuleHarmonyIds.Core] = new List<string> { ModuleHarmonyIds.Core },
            }) != null, "A self-dependency must be reported as a cycle.");

            // The two nodes added because Contracted already depends on them. Atmosphere gaining a
            // soft dependency back on Contracted is the same two-node cycle in a quieter corner.
            Assert(FindCycle(new Dictionary<string, List<string>>(StringComparer.Ordinal)
            {
                [ModuleHarmonyIds.Core] = new List<string>(),
                [ModuleHarmonyIds.Contracted] = new List<string> { ModuleHarmonyIds.Core, AtmosphereGuid, BloodFxGuid },
                [AtmosphereGuid] = new List<string> { ModuleHarmonyIds.Contracted },
                [BloodFxGuid] = new List<string>(),
            }) != null, "A cycle through Atmosphere must be caught.");

            Assert(FindCycle(new Dictionary<string, List<string>>(StringComparer.Ordinal)
            {
                [ModuleHarmonyIds.Core] = new List<string>(),
                [ModuleHarmonyIds.Contracted] = new List<string> { ModuleHarmonyIds.Core, AtmosphereGuid, BloodFxGuid },
                [AtmosphereGuid] = new List<string>(),
                [BloodFxGuid] = new List<string> { ModuleHarmonyIds.Contracted },
            }) != null, "A cycle through BloodFX must be caught.");

            // The parser's own contract: an argument nobody classified must come back as
            // unresolvable, not vanish. A dropped edge is a cycle the detector cannot see, which
            // is the failure mode this fixture exists for.
            const string synthetic =
                "[BepInPlugin(Guid, Name, Version)]\n"
                + "[BepInDependency(\"com.y4ngz.core\", BepInDependency.DependencyFlags.HardDependency)]\n"
                + "[BepInDependency(SomeOtherMod.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]\n"
                + "// [BepInDependency(\"com.example.commented\", ...)] a comment is not a declaration\n"
                + "[BepInDependency(\n"
                + "    Y4NGZCore.Lifecycle.ModuleHarmonyIds.ShipSystems,\n"
                + "    BepInDependency.DependencyFlags.SoftDependency)]\n"
                // Fully qualified, and a space before the paren. Both are legal C# and both used
                // to be skipped silently by a tighter attribute pattern.
                + "[BepInEx.BepInDependency(\"com.y4ngz.company\", BepInEx.BepInDependency.DependencyFlags.SoftDependency)]\n"
                + "[BepInDependency (\"com.y4ngz.atmosphere\", BepInDependency.DependencyFlags.SoftDependency)]\n"
                // A concatenated literal: quote-stripping yields garbage, so it must be reported
                // rather than filtered out later as "not one of ours".
                + "[BepInDependency(\"com.y4ngz\" + \".bloodfx\", BepInDependency.DependencyFlags.SoftDependency)]\n";

            List<string> parsed = ParseBepInDependencyGuids(synthetic, out List<string> unresolved);

            AssertSequence(
                new[] { ModuleHarmonyIds.Core, ModuleHarmonyIds.ShipSystems, ModuleHarmonyIds.Contracted, AtmosphereGuid },
                parsed,
                "The parser must read a plain literal, an attribute wrapped across lines, a fully "
                + "qualified [BepInEx.BepInDependency(...)] and one with a space before the paren — "
                + "and must ignore a commented-out one.");
            AssertSequence(new[] { "SomeOtherMod.PluginGuid", "\"com.y4ngz\" + \".bloodfx\"" }, unresolved,
                "An argument that is neither a plain literal nor a whitelisted constant must be "
                + "reported as unresolvable so the live check can fail on it — a concatenated "
                + "literal included, because quote-stripping it produces a GUID nobody declares "
                + "and the graph would silently lose the edge.");

            // And the whitelisted third-party constants must resolve to the external marker rather
            // than to a node, or every profile-compat dependency would look like one of ours.
            Assert(ResolveGuidExpression("Layout.ShipLayoutModIntegration.WiderShipModGuid") == ExternalGuid,
                "A whitelisted third-party constant must resolve to the external marker.");
            Assert(ResolveGuidExpression("Whatever.SomethingNew") == null,
                "An unknown constant must resolve to null, not to a guess.");
        }

        /// <summary>
        /// The four constants <see cref="ResolveGuidExpression"/> whitelists as
        /// <see cref="ExternalGuid"/> must still hold another author's GUID.
        ///
        /// <para><b>The hole this closes.</b> The whitelist matches on the constant's <em>name</em>,
        /// so it says "whatever <c>WiderShipModGuid</c> holds is not ours" and drops the edge. Point
        /// that constant at a Y4NGZ GUID — a plausible enough edit, since these constants live in
        /// our own files — and a real edge between two of our plugins would be dropped as foreign,
        /// with the cycle detector none the wiser. Reading the literal out of the defining source is
        /// what makes the whitelist a statement about values rather than about spelling.</para>
        /// </summary>
        private static void WhitelistedExternalConstantsStillHoldForeignGuids(string root)
        {
            (string File, string[] Path, string Constant, string Value)[] whitelisted =
            {
                ("LethalPhonesCompat.cs",
                    new[] { "src", "LethalCCTV", "Core", "Compat", "LethalPhonesCompat.cs" },
                    "PLUGIN_GUID", "LethalPhones"),
                ("ShipLayoutModIntegration.cs",
                    new[] { "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Layout", "ShipLayoutModIntegration.cs" },
                    "WiderShipModGuid", "mborsh.WiderShipMod"),
                ("ShipLayoutModIntegration.cs",
                    new[] { "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Layout", "ShipLayoutModIntegration.cs" },
                    "TwoStoryShipModGuid", "MelanieMelicious.2StoryShip"),
                ("ShipLayoutModIntegration.cs",
                    new[] { "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Layout", "ShipLayoutModIntegration.cs" },
                    "CustomPostersModGuid", "CustomPosters"),
            };

            var ours = new HashSet<string>(StringComparer.Ordinal)
            {
                ModuleHarmonyIds.Core, ModuleHarmonyIds.Contracted, ModuleHarmonyIds.ShipSystems,
                ModuleHarmonyIds.TerminalUpgrades,
                LethalCctvGuid, AtmosphereGuid, BloodFxGuid,
            };

            foreach ((string label, string[] path, string constant, string value) in whitelisted)
            {
                string text = Read(root, path);

                Assert(System.Text.RegularExpressions.Regex.IsMatch(
                        text,
                        @"\b" + System.Text.RegularExpressions.Regex.Escape(constant)
                        + @"\s*=\s*""" + System.Text.RegularExpressions.Regex.Escape(value) + @"""\s*;"),
                    $"{label}: {constant} must still be \"{value}\". ResolveGuidExpression "
                    + "whitelists it by NAME as another author's GUID and drops the edge; if its "
                    + "value changed, that drop is now a lie.");

                Assert(!ours.Contains(value),
                    $"{label}: {constant} is whitelisted as external but its value '{value}' is one "
                    + "of ours. Remove it from the ExternalGuid whitelist — a real edge between two "
                    + "Y4NGZ plugins is being dropped as foreign and the cycle detector cannot see it.");
            }
        }

        /// <summary>Depth-first search; returns the cycle as a path, or null.</summary>
        private static List<string> FindCycle(Dictionary<string, List<string>> edges)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var stack = new List<string>();
            var onStack = new HashSet<string>(StringComparer.Ordinal);

            foreach (string node in edges.Keys)
            {
                List<string> found = Walk(node);
                if (found != null)
                    return found;
            }

            return null;

            List<string> Walk(string node)
            {
                if (onStack.Contains(node))
                {
                    int from = stack.IndexOf(node);
                    var cycle = stack.Skip(from).ToList();
                    cycle.Add(node);
                    return cycle;
                }

                if (!visited.Add(node))
                    return null;

                onStack.Add(node);
                stack.Add(node);

                if (edges.TryGetValue(node, out List<string> next))
                {
                    foreach (string target in next)
                    {
                        List<string> found = Walk(target);
                        if (found != null)
                            return found;
                    }
                }

                stack.RemoveAt(stack.Count - 1);
                onStack.Remove(node);
                return null;
            }
        }

        /// <summary>
        /// Every <c>[BepInDependency(...)]</c> in <paramref name="text"/>, resolved through
        /// <see cref="ResolveGuidExpression"/>. Arguments nobody has classified come back in
        /// <paramref name="unresolvable"/> for the caller to fail on; they are never dropped.
        ///
        /// <para>Regex over the comment-stripped source rather than a per-line scan, so an
        /// attribute wrapped across lines is still parsed. Comment-stripped because a doc comment
        /// discussing <c>BepInDependency</c> — this repository has several, including the one that
        /// records why the removed edge may not come back — is not a declaration.</para>
        /// </summary>
        private static List<string> ParseBepInDependencyGuids(string text, out List<string> unresolvable)
        {
            var guids = new List<string>();
            unresolvable = new List<string>();

            string code = string.Join("\n", CodeLines(text));

            foreach (System.Text.RegularExpressions.Match match in
                     System.Text.RegularExpressions.Regex.Matches(
                         code,
                         // Deliberately loose on the attribute head: `[BepInEx.BepInDependency(`
                         // and `[BepInDependency (` are both legal C# and both used to slip past a
                         // tighter pattern silently, which is the same "invisible edge" failure the
                         // unresolvable-argument rule exists to prevent.
                         @"\[\s*(?:BepInEx\.)?BepInDependency\s*\(\s*([^,)]+)",
                         System.Text.RegularExpressions.RegexOptions.Singleline))
            {
                string argument = match.Groups[1].Value.Trim();
                string resolved = ResolveGuidExpression(argument);

                if (resolved == null)
                    unresolvable.Add(argument);
                else if (resolved != ExternalGuid)
                    guids.Add(resolved);
            }

            return guids;
        }

        /// <summary>
        /// One argument expression to a GUID, <see cref="ExternalGuid"/> for a deliberately
        /// whitelisted third-party constant, or <c>null</c> for "unclassified" — which the caller
        /// turns into a failure. Never guess: an argument this does not recognise is an edge the
        /// cycle detector would not see.
        /// </summary>
        private static string ResolveGuidExpression(string argument)
        {
            if (argument.StartsWith("\"", StringComparison.Ordinal) && argument.EndsWith("\"", StringComparison.Ordinal))
            {
                string value = argument.Substring(1, argument.Length - 2);

                // `"com.y4ngz" + ".company"` starts and ends with a quote, so naive stripping
                // yields `com.y4ngz" + ".company` — a GUID no plugin declares, which then fails
                // the `declared.Contains` filter and is dropped without a word. A concatenated
                // literal is an edge this parser cannot evaluate, so it must say so.
                if (value.Contains('"') || argument.Contains('+'))
                    return null;

                return value;
            }

            // Our own GUID constants. These are the edges that matter.
            if (argument.EndsWith("CorePlugin.PluginGuid", StringComparison.Ordinal)
                || argument.EndsWith("ModuleHarmonyIds.Core", StringComparison.Ordinal))
                return ModuleHarmonyIds.Core;
            if (argument.EndsWith("ModuleHarmonyIds.Contracted", StringComparison.Ordinal))
                return ModuleHarmonyIds.Contracted;
            if (argument.EndsWith("ModuleHarmonyIds.ShipSystems", StringComparison.Ordinal))
                return ModuleHarmonyIds.ShipSystems;
            if (argument.EndsWith("ModuleHarmonyIds.MonitorTakeover", StringComparison.Ordinal))
                return ModuleHarmonyIds.MonitorTakeover;
            if (argument.EndsWith("ModuleHarmonyIds.Ui", StringComparison.Ordinal))
                return ModuleHarmonyIds.Ui;
            if (argument.EndsWith("LethalCCTVPlugin.PluginGuid", StringComparison.Ordinal))
                return LethalCctvGuid;
            if (argument.EndsWith("AtmospherePlugin.PluginGuid", StringComparison.Ordinal))
                return AtmosphereGuid;
            if (argument.EndsWith("BloodFXPlugin.PluginGuid", StringComparison.Ordinal))
                return BloodFxGuid;

            // Constants that hold ANOTHER author's GUID. Whitelisted one by one, on purpose: the
            // point of this table is that adding a dependency through a new constant makes the
            // suite fail until somebody says which side of the line it is on.
            if (argument.EndsWith("LethalPhonesCompat.PLUGIN_GUID", StringComparison.Ordinal)
                // #727: mrov's WeatherRegistry, named only to lend weather names to the card.
                || argument.EndsWith("WeatherChangeAlerts.WeatherRegistryGuid", StringComparison.Ordinal)
                // #802: malco's Lategame Upgrades, whose contracts Contracted assigns.
                || argument.EndsWith("LategameUpgradesCompat.PluginGuid", StringComparison.Ordinal)
                || argument.EndsWith("ShipLayoutModIntegration.WiderShipModGuid", StringComparison.Ordinal)
                || argument.EndsWith("ShipLayoutModIntegration.TwoStoryShipModGuid", StringComparison.Ordinal)
                || argument.EndsWith("ShipLayoutModIntegration.CustomPostersModGuid", StringComparison.Ordinal))
                return ExternalGuid;

            return null;
        }

        private static bool DeclaresGuid(string text, string guid)
        {
            return text.Contains("\"" + guid + "\"", StringComparison.Ordinal)
                   || (guid == ModuleHarmonyIds.Contracted && text.Contains("ModuleHarmonyIds.Contracted;", StringComparison.Ordinal))
                   || (guid == ModuleHarmonyIds.ShipSystems && text.Contains("ModuleHarmonyIds.ShipSystems;", StringComparison.Ordinal))
                   || (guid == ModuleHarmonyIds.TerminalUpgrades && text.Contains("ModuleHarmonyIds.TerminalUpgrades;", StringComparison.Ordinal))
                   || (guid == ModuleHarmonyIds.MonitorTakeover && text.Contains("ModuleHarmonyIds.MonitorTakeover;", StringComparison.Ordinal));
        }

        // ------------------------------------------- the plugin component's own OnDestroy

        /// <summary>
        /// <b>A plugin component's <c>OnDestroy</c> may not tear the plugin down while the
        /// plugin's own host object is alive.</b>
        ///
        /// <para><b>What this pins.</b> Every Y4NGZ plugin puts its runtime on a self-owned
        /// <c>HideAndDontSave</c> + <c>DontDestroyOnLoad</c> host precisely so another mod's
        /// <c>GameObject.Find("BepInEx_Manager")</c> cleanup cannot reach it (#393). But the
        /// <c>BaseUnityPlugin</c> component itself still rides on that shared manager object, and
        /// its <c>OnDestroy</c> ran the FULL teardown as a "safety net". So when the shared object
        /// died, the safety net did the damage the host object had been moved to avoid:
        /// <c>ModuleTickRegistry.RunTeardown(owner)</c> removed that owner's tick registrations
        /// and latched the owner against ever re-registering, and <c>Harmony.UnpatchSelf</c>
        /// stripped its patches — while the host went on pumping the registry, now without them.
        /// </para>
        ///
        /// <para><b>Observed.</b> On the Ship-Systems-only profile, one line after
        /// <c>"Chainloader startup complete"</c>, BetterArmory and Y4NGZUpgrades each logged their
        /// own detection of the shared object being destroyed. Y4NGZShipSystems logged nothing —
        /// the loud "host destroyed" message lives on <c>ShipSystemsHost.OnDestroy</c>, which
        /// never ran because the host survived — and produced no monitor row, no power display and
        /// no fuel chute for the rest of the session.</para>
        ///
        /// <para><b>Why source text.</b> The trigger is a Unity <c>OnDestroy</c> on a
        /// <c>BaseUnityPlugin</c>; there is no engine in this harness. What can be checked here is
        /// the shape that makes the difference: the method must consult the live host before it
        /// reaches the teardown. LethalCCTV declares no <c>OnDestroy</c> at all, which is the same
        /// guarantee by the shorter route, so it is checked for absence instead.</para>
        /// </summary>
        private static void APluginComponentsOwnDestroyDoesNotTearDownALiveHost(string root)
        {
            const string Guard = "_host != null && _host.IsActivated";

            (string Label, string[] Path, string HostType, string Teardown)[] guarded =
            {
                ("Y4NGZCompany.Plugin",
                    new[] { "src", "Y4NGZCompany", "Plugin.cs" },
                    "Y4NGZCompanyHost",
                    "Y4NGZCompanyHost.TearDown("),
                ("ShipSystemsPlugin",
                    new[] { "src", "Y4NGZShipSystems", "ShipSystems", "ShipSystemsPlugin.cs" },
                    "ShipSystemsHost",
                    "ShipSystemsHost.TearDown("),
                // #614 task 3.1. The third plugin to grow a host, and therefore the third that can
                // reproduce the defect. Added with the plugin, in the same change: a guarded
                // OnDestroy that no scan covers is a guarantee nobody is holding.
                ("MonitorTakeoverPlugin",
                    new[] { "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "MonitorTakeoverPlugin.cs" },
                    "MonitorTakeoverHost",
                    "MonitorTakeoverHost.TearDown("),
            };

            foreach ((string label, string[] path, string hostType, string teardown) in guarded)
            {
                string text = Read(root, path);

                // The plugin component's OnDestroy, not the host's: the host's is the one that
                // SHOULD tear down, and it is declared later in the same file.
                string body = Between(text, "private void OnDestroy()", "\n        }");
                Assert(body.Length > 0, $"{label}: no OnDestroy found to check.");

                Assert(body.Contains(Guard, StringComparison.Ordinal),
                    $"{label}.OnDestroy must guard on `{Guard}` before tearing anything down. This "
                    + "component lives on BepInEx's shared manager GameObject, which another mod "
                    + "can destroy mid-session; a live AND activated host means the plugin is "
                    + "still running and this is not a shutdown. The IsActivated half is not "
                    + "decoration — a host created by an Awake that threw before Activate is "
                    + "non-null, and its own OnDestroy returns at its !_activated early-out, so "
                    + "dropping it makes the real teardown unreachable from either side.");

                int guard = body.IndexOf(Guard, StringComparison.Ordinal);
                int call = body.IndexOf(teardown, StringComparison.Ordinal);
                Assert(guard >= 0 && call > guard,
                    $"{label}.OnDestroy reaches {teardown.TrimEnd('(')} before its live-host guard. "
                    + "The guard has to come first or it guards nothing.");

                Assert(body.Contains("LogWarning", StringComparison.Ordinal),
                    $"{label}.OnDestroy must say once that the shared manager object went down and "
                    + "that nothing was torn down. Silence here is what cost a whole session's "
                    + "diagnosis.");

                // The guard's correctness rests entirely on `_host` being a UnityEngine.Object:
                // `_host != null` is Unity's OVERLOADED null, which reports true for a C# object
                // whose native half has been destroyed. Retype the field to `object` — a plausible
                // refactor, and one the string checks above cannot see — and the operator silently
                // becomes reference equality, the guard stops detecting a destroyed host, and the
                // teardown that this whole method exists to reach becomes unreachable.
                Assert(System.Text.RegularExpressions.Regex.IsMatch(
                        text,
                        @"^\s*private\s+" + System.Text.RegularExpressions.Regex.Escape(hostType) + @"\s+_host\s*;",
                        System.Text.RegularExpressions.RegexOptions.Multiline),
                    $"{label}: the `_host` field must stay declared as `private {hostType} _host;`. "
                    + "The OnDestroy guard depends on Unity's overloaded null operator, which only "
                    + "exists on UnityEngine.Object; any other static type makes `_host != null` "
                    + "plain reference equality and the guard stops working with no error.");

                Assert(System.Text.RegularExpressions.Regex.IsMatch(
                        text,
                        @"\bclass\s+" + System.Text.RegularExpressions.Regex.Escape(hostType) + @"\s*:\s*MonoBehaviour\b"),
                    $"{label}: {hostType} must keep deriving from MonoBehaviour — that is what "
                    + "supplies both the overloaded null the guard reads and the OnDestroy that "
                    + "handles the case the guard defers to.");
            }

            string cctv = Read(root, "src", "LethalCCTV", "LethalCCTVPlugin.cs");
            Assert(!cctv.Contains("private void OnDestroy()", StringComparison.Ordinal),
                "LethalCCTVPlugin must keep declaring no OnDestroy. It is the plugin that survived "
                + "the shared manager object being destroyed on the profile where the other two "
                + "did not, and adding one would recreate the defect.");
        }

        /// <summary>
        /// The consequence, executed against the real registry: a teardown for one owner — whoever
        /// called it and for whatever reason — is permanent and silent. The owner's subscribers
        /// vanish from a pump that keeps running, and the owner may never re-register, and nothing
        /// is written anywhere. That is why the call site above has to be guarded rather than
        /// merely logged.
        /// </summary>
        private static void AStrayTeardownStripsAnOwnerForTheRestOfTheProcessAndSaysNothing()
        {
            Fresh();
            var log = new List<string>();
            var warnings = new List<string>();
            ModuleTickRegistry.WarningSink = warnings.Add;

            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Core, ModuleTickOrder.ModuleHandshake, "handshake", () => log.Add("handshake"));
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.ShipSystems, ModuleTickOrder.ShipSystems, "ship", () => log.Add("ship"));
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.ShipSystems, ModuleTeardownOrder.ShipSystems, "ship-shutdown", () => { });

            ModuleTickRegistry.Tick(1);
            AssertSequence(new[] { "handshake", "ship" }, log, "Both subscribers tick before the stray teardown.");

            // What the plugin component's OnDestroy used to do when BepInEx's shared manager
            // GameObject was destroyed by another mod, with this plugin's own host still alive.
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

            ModuleTickRegistry.WarningSink = null;
        }

        private static void HostPumpsTheRegistryAndNothingElse(string root)
        {
            string plugin = Read(root, "src", "Y4NGZCompany", "Plugin.cs");
            string lateUpdate = Between(plugin, "private void LateUpdate()", "private void OnApplicationQuit()");

            // #613 task 2.1: two hosts now, and the pump is frame-scoped. Both properties are
            // load-bearing and fail in opposite directions - a host that does not pump stops
            // ticking whenever the other plugin is absent, and a host that pumps unscoped runs
            // every subscriber twice a frame when both are present.
            string shipLateUpdate = Between(
                Read(root, "src", "Y4NGZShipSystems", "ShipSystems", "ShipSystemsPlugin.cs"),
                "private void LateUpdate()",
                "private void OnApplicationQuit()");
            string terminalUpgradesLateUpdate = Between(
                Read(root, "src", "Y4NGZTerminalUpgrades", "TerminalUpgrades", "TerminalUpgradesPlugin.cs"),
                "private void LateUpdate()",
                "private void OnApplicationQuit()");

            foreach (string body in new[] { lateUpdate, shipLateUpdate, terminalUpgradesLateUpdate })
            {
                Assert(body.Contains("ModuleTickRegistry.Tick(Time.frameCount);"),
                    "Every host's LateUpdate must pump the ordered registry, frame-scoped.");
                Assert(!body.Contains("ModuleTickRegistry.Tick();"),
                    "A host must not call the unscoped Tick(): with more than one host that runs "
                    + "every subscriber once per host per frame.");
            }

            string[] mustNotBeCalledDirectly =
            {
                "QuotaProgressionRegistry.Tick()",
                "StorePurchaseNetwork.Tick()",
                "ShipSystemsBootstrap.Tick()",
                "GameplayUiVisibility.PublishCurrentState()",
                "TickForcedCriticalFinisherBackstop()",
                "LocalInputStateWatchdog.Tick()",
            };

            foreach (string call in mustNotBeCalledDirectly)
            {
                Assert(!lateUpdate.Contains(call),
                    $"LateUpdate must not still call {call} directly; it is a registration now, "
                    + "and both would run it twice per frame.");
            }
        }

        /// <summary>
        /// Every tick registration must happen before its own bootstrap's config early-return.
        /// The pre-split host called all six unconditionally, so a subscriber registered behind
        /// an enable flag would stop ticking for a config that used to keep ticking — a silent
        /// behaviour change in exactly the code path nobody exercises.
        /// </summary>
        private static void EverySubscriberRegistersBeforeItsOwnEarlyReturn(string root)
        {
            AssertRegistersBeforeFirstReturn(
                Read(root, "src", "Y4NGZShipSystems", "Bootstrap", "ShipSystemsBootstrap.cs"),
                "internal static void Initialize(", "ShipSystemsBootstrap");
            AssertRegistersBeforeFirstReturn(
                Read(root, "src", "Y4NGZTerminalUpgrades", "Bootstrap", "TerminalUpgradesBootstrap.cs"),
                "internal static void Initialize(", "TerminalUpgradesBootstrap");
            AssertRegistersBeforeFirstReturn(
                Read(root, "src", "Y4NGZTerminalUpgrades", "Bootstrap", "StoreBootstrap.cs"),
                "internal static void Initialize(", "StoreBootstrap");
            AssertRegistersBeforeFirstReturn(
                Read(root, "src", "Y4NGZCompany", "Bootstrap", "BundyBootstrap.cs"),
                "internal static void Initialize(", "BundyBootstrap");
            AssertRegistersBeforeFirstReturn(
                Read(root, "src", "Y4NGZCompany", "Experience", "Diagnostics", "LocalInputStateWatchdog.cs"),
                "internal static void Initialize(", "LocalInputStateWatchdog");
        }

        /// <summary>
        /// "Before any config is read" is the testable form of "before the config early-return".
        /// Reading a <c>ConfigEntry.Value</c> is the first thing any of these Initialize methods
        /// does that can lead to an early return, so a registration that precedes every
        /// <c>.Value)</c> in the method necessarily precedes every config-gated return.
        ///
        /// <para>Deliberately not "before the first <c>return;</c>": the watchdog's first return
        /// is its idempotence guard (<c>if (_initialized) return;</c>), and registering ahead of
        /// <em>that</em> would double-register on a second call — the opposite of the bug this
        /// check is for.</para>
        /// </summary>
        private static void AssertRegistersBeforeFirstReturn(string source, string entryPoint, string label)
        {
            int start = source.IndexOf(entryPoint, StringComparison.Ordinal);
            if (start < 0)
            {
                Fail($"Could not find {label}'s Initialize.");
                return;
            }

            int register = source.IndexOf("ModuleTickRegistry.RegisterTick(", start, StringComparison.Ordinal);
            int firstConfigRead = source.IndexOf(".Value)", start, StringComparison.Ordinal);

            Assert(register >= 0, $"{label} must register its per-frame subscriber.");
            Assert(register >= 0 && (firstConfigRead < 0 || register < firstConfigRead),
                $"{label} must register before it reads any config value, so a config-disabled "
                + "module still ticks exactly as it did before the registry existed. The "
                + "pre-split host called every tick unconditionally.");
        }

        /// <summary>
        /// Not executable here: <c>ModuleLog</c> holds a <c>BepInEx.Logging.ManualLogSource</c>
        /// and linking it would drag the engine into this closure. Asserted as source text
        /// instead, because the property is worth pinning: log calls happen from static
        /// initialisers and from Harmony patches that can fire before any bootstrap has bound a
        /// channel, and a null there turns a diagnostic into a NullReferenceException in exactly
        /// the situation diagnostics exist for.
        /// </summary>
        private static void LogChannelsNeverReturnNull(string root)
        {
            string source = Read(root, "src", "Y4NGZCore", "Core", "Diagnostics", "ModuleLog.cs");

            string[] channels = { "Contracts", "Bundy", "ShipSystems", "Store", "Terminal", "Takeover" };
            foreach (string channel in channels)
            {
                Assert(source.Contains($"public static ManualLogSource {channel}"),
                    $"ModuleLog must expose a '{channel}' channel — one per bootstrap that had a "
                    + "Log, so the sweep is a rename and never a merge.");
            }

            int getters = CountOccurrences(source, "?? CoreDiagnostics.Log");
            Assert(getters == channels.Length,
                $"All {channels.Length} channels must fall back to CoreDiagnostics rather than "
                + $"return null; {getters} do.");
        }

        /// <summary>
        /// The acceptance criterion for this task, as a grep, because the failure it guards
        /// against is a future edit rather than a current call: no file outside a feature's own
        /// future assembly may name that feature's bootstrap type.
        ///
        /// <para>Assembly membership comes from <see cref="AssemblyOf"/>. Until #614 task 3.1 that
        /// was a table implementing the split plan against a monolithic source tree, because
        /// directory position was not assembly membership: <c>ShipSystems/Takeover/</c> was Monitor
        /// Takeover's, four Company-side <c>Core/</c> files each landed somewhere different, and one
        /// file under <c>Takeover/</c> shipped with Contracted. Three waves of extraction have made
        /// most of that mapping REAL — a file's project directory now IS its assembly for
        /// everything that has moved — so <see cref="AssemblyOf"/> is a project-root lookup with a
        /// much shorter override list for the files that have not moved yet.</para>
        ///
        /// <para><b>The scan follows the code across all three feature projects (#614 task 3.1).</b>
        /// Scanning only <c>src/Y4NGZCompany</c> would have gone quietly from checking every
        /// feature's files to checking one feature's — the same "green count over the wrong set"
        /// failure this suite exists to catch, and the exact shape #613 task 2.1 had to fix in
        /// <see cref="EveryRegistrationNamesItsOwner"/>.</para>
        /// </summary>
        private static void NoFileNamesAnotherAssembliesBootstrap(string root)
        {
            var owners = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ContractsBootstrap"] = "Contracted",
                ["BundyPlugin"] = "Contracted",
                ["ShipSystemsBootstrap"] = "ShipSystems",
                // #666: the terminal, store and command bootstraps moved with their systems.
                ["TerminalUpgradesBootstrap"] = "TerminalUpgrades",
                ["StoreBootstrap"] = "TerminalUpgrades",
                ["TerminalBootstrap"] = "TerminalUpgrades",
                ["TakeoverBootstrap"] = "MonitorTakeover",
            };

            int coreFilesScanned = 0;
            foreach (string file in OwnershipScanSourceFiles(root))
            {
                string assembly = AssemblyOf(root, file);
                if (assembly == "Core")
                    coreFilesScanned++;
                string text = File.ReadAllText(file);

                foreach (KeyValuePair<string, string> owner in owners)
                {
                    if (assembly == owner.Value)
                        continue;

                    foreach (string line in CodeLines(text))
                    {
                        if (!NamesBootstrapType(line, owner.Key))
                            continue;

                        Fail($"{Relative(root, file)} ({assembly}) names {owner.Value}'s "
                             + $"bootstrap type {owner.Key}: {line.Trim()}");
                        break;
                    }
                }
            }

            // A scan that silently stopped reading a root would still print the Pass above. This is
            // the count that makes "Core is covered" a fact rather than an intention: the number
            // only has to be non-trivial, not exact, because the guarantee is "the root is being
            // read", and pinning an exact file count would fail on every unrelated Core addition.
            Assert(coreFilesScanned > 50,
                $"The ownership scan must actually read src/Y4NGZCore; it saw {coreFilesScanned} "
                + "files there. Core is held to the strictest rule of the four — it may name no "
                + "feature's bootstrap at all — and a root nothing enumerates is a rule nobody "
                + "enforces. HudSuppressionRegistry.cs lives there now.");

            Assert(File.Exists(Path.Combine(
                    root, "src", "Y4NGZCore", "Experience", "UITheme", "HudSuppressionRegistry.cs")),
                "HudSuppressionRegistry.cs must be in src/Y4NGZCore. It moved there in #614 task "
                + "3.1 because Monitor Takeover's TakeoverManager is one of the two holders the "
                + "registry exists to reconcile, and the other is Contracted's — a registry that "
                + "is not shared reintroduces the #451 duelling-snapshot bug at the assembly "
                + "boundary. If it moves again, this scan's coverage of it moves with it.");

            AssertBootstrapTypeMatcherMatchesWhatItClaimsTo();

            Pass("No file names another future assembly's bootstrap type.");
        }

        /// <summary>
        /// Fixtures for <see cref="NamesBootstrapType"/>, on the same principle as
        /// <see cref="AssertPluginTypePatternMatchesWhatItClaimsTo"/>: this scan's matcher has now
        /// been wrong once, in the direction that produces a false FAILURE, and the fix narrowed
        /// it. A narrowing with no fixtures is a narrowing nobody can audit — the next person to
        /// widen the exclusion would silently turn the check off.
        /// </summary>
        private static void AssertBootstrapTypeMatcherMatchesWhatItClaimsTo()
        {
            (string Line, string Type)[] mustMatch =
            {
                ("            BundyPlugin.Initialize(Config, Logger, hostObject, harmony);", "BundyPlugin"),
                ("            Y4NGZCompany.Bootstrap.TakeoverBootstrap.Log?.LogWarning(\"x\");", "TakeoverBootstrap"),
                ("        internal static ShipSystemsBootstrap Resolve() => null;", "ShipSystemsBootstrap"),
                // The type half of a declaration: an identifier sits between the name and the '=',
                // so the assignment exclusion must NOT fire.
                ("            TakeoverBootstrap bootstrap = null;", "TakeoverBootstrap"),
            };

            (string Line, string Type)[] mustNotMatch =
            {
                // The live case that made this method necessary: Core's own GUID table.
                ("        public const string BundyPlugin = \"com.y4ngz.company.bundy\";", "BundyPlugin"),
                ("            BundyPlugin = null;", "BundyPlugin"),
                // A different type whose name merely contains the owner's.
                ("            ContractsBootstrapHelper.Run();", "ContractsBootstrap"),
                // Not mentioned at all.
                ("            ModuleTickRegistry.Tick(Time.frameCount);", "TakeoverBootstrap"),
            };

            foreach ((string line, string type) in mustMatch)
            {
                Assert(NamesBootstrapType(line, type),
                    $"The bootstrap-type matcher must match '{line.Trim()}' for {type}. Losing a "
                    + "real cross-assembly reference is the failure this whole scan exists to "
                    + "prevent.");
            }

            foreach ((string line, string type) in mustNotMatch)
            {
                Assert(!NamesBootstrapType(line, type),
                    $"The bootstrap-type matcher must NOT match '{line.Trim()}' for {type}. A "
                    + "false failure here is a scan somebody eventually deletes.");
            }
        }

        /// <summary>
        /// True when <paramref name="line"/> uses <paramref name="typeName"/> as a TYPE — a member
        /// access (<c>Name.Member</c>) or the type half of a declaration (<c>Name variable</c>).
        ///
        /// <para><b>The exclusion is why this is a method (#614 task 3.1 follow-up).</b> The old
        /// inline test was <c>line.Contains(Name + ".") || line.Contains(Name + " ")</c>, and the
        /// second arm cannot tell a type from an identifier that merely spells the same. Extending
        /// the scan to Y4NGZCore surfaced exactly that:
        /// <c>ModuleHarmonyIds.cs</c> declares <c>public const string BundyPlugin =
        /// "com.y4ngz.company.bundy";</c> — a GUID constant Core owns and documents, naming no
        /// type at all, in an assembly that cannot reference Contracted in either direction. The
        /// bare-name arm matched it and reported a violation that does not exist.</para>
        ///
        /// <para>So a line that <em>declares or assigns</em> an identifier of that exact name
        /// (<c>Name =</c> or <c>Name;</c>, with the name immediately before the operator) is not a
        /// type reference. This masks nothing real: a genuine cross-assembly use is
        /// <c>Name.Member</c> (first arm, untouched) or <c>Name someLocal</c> (which has an
        /// identifier between the name and any <c>=</c>, so the exclusion does not fire). Only
        /// <c>Name = …</c>, an assignment to a variable spelled like the type, is skipped, and
        /// that was never a type reference.</para>
        /// </summary>
        private static bool NamesBootstrapType(string line, string typeName)
        {
            if (!line.Contains(typeName + ".", StringComparison.Ordinal)
                && !line.Contains(typeName + " ", StringComparison.Ordinal))
            {
                return false;
            }

            if (line.Contains(typeName + ".", StringComparison.Ordinal))
                return true;

            return !System.Text.RegularExpressions.Regex.IsMatch(
                line,
                @"\b" + System.Text.RegularExpressions.Regex.Escape(typeName) + @"\s*[=;]");
        }

        /// <summary>
        /// <c>Y4NGZCompany.Plugin</c> is Contracted's plugin type, and its members are
        /// <c>internal</c>. Only a file that ships with Contracted may name them.
        ///
        /// <para><b>Why this exists (#612 task 1.4, R3).</b> The bootstrap scan above catches a
        /// file naming another feature's <em>bootstrap</em>. It did not catch the same mistake
        /// made against Contracted's <em>plugin</em> type, and completing the ownership model
        /// found four live instances of exactly that:
        /// <c>QuotaProgressionUnlockPatches.cs:80</c> and
        /// <c>QuotaProgressionDebugApi.cs:29</c> (both Monitor Takeover's),
        /// <c>RouteFeatureApi.cs:86</c> (Ship Systems'), and
        /// <c>HudSuppressionRegistry.cs:184</c> — the worst of the four, since that file moves to
        /// Y4NGZCore, which has no reference to Y4NGZCompany in either direction and could never
        /// have compiled it. Every one was a one-line <c>Plugin.Log</c> call, invisible to the
        /// compiler today and fatal at the boundary. One scan for the whole class is what stops
        /// the fifth.</para>
        ///
        /// <para><c>Plugin.Guid</c> is included deliberately: it is <c>public const</c>, so it
        /// would survive the boundary as a copied literal rather than fail to compile — a file
        /// in another assembly silently baking in Contracted's GUID is worse than a build error,
        /// not better.</para>
        /// </summary>
        private static void OnlyContractedNamesContractedsPluginType(string root)
        {
            string pluginFile = Path.Combine(root, "src", "Y4NGZCompany", "Plugin.cs");

            AssertPluginTypePatternMatchesWhatItClaimsTo();
            var pattern = new System.Text.RegularExpressions.Regex(PluginTypeReferencePattern);

            // #614 task 3.1: all three feature projects AND Y4NGZCore, for the reason given on
            // OwnershipScanRoots. A Ship Systems or Monitor Takeover file reaching
            // Y4NGZCompany.Plugin is now a hard compile break rather than a latent one, but
            // Plugin.Guid is `public const` and would still survive the boundary as a copied
            // literal, silently baking Contracted's GUID into another plugin. Core is the root
            // this check most needs: HudSuppressionRegistry.cs:184 was one of the four original
            // violations this method was written for, and that file is in Y4NGZCore now.
            foreach (string file in OwnershipScanSourceFiles(root))
            {
                // Plugin.cs declares them; naming its own members is not a cross-assembly reach.
                if (string.Equals(file, pluginFile, StringComparison.OrdinalIgnoreCase))
                    continue;

                string assembly = AssemblyOf(root, file);
                if (assembly == "Contracted")
                    continue;

                foreach (string line in CodeLines(File.ReadAllText(file)))
                {
                    if (!pattern.IsMatch(line))
                        continue;

                    Fail($"{Relative(root, file)} ({assembly}) names Contracted's plugin type: "
                         + $"{line.Trim()} — Y4NGZCompany.Plugin's members are internal to "
                         + "Contracted. Log through a Y4NGZCore.Diagnostics.ModuleLog channel, or "
                         + "CoreDiagnostics for a file bound for Y4NGZCore.");
                    break;
                }
            }

            Pass("Only Contracted-owned files name Contracted's plugin type.");
        }

        /// <summary>
        /// The scan above is only as good as its pattern, and its pattern has been wrong once
        /// (#612 task 1.4, D1) in the direction that produces a false pass. So the pattern gets
        /// its own fixtures — both the forms it must catch and the forms it must not.
        /// </summary>
        private static void AssertPluginTypePatternMatchesWhatItClaimsTo()
        {
            var pattern = new System.Text.RegularExpressions.Regex(PluginTypeReferencePattern);

            string[] mustMatch =
            {
                "Plugin.Log?.LogWarning(\"x\");",
                "            Instance = Y4NGZCompany.Plugin.Instance;",
                "if (id == Y4NGZCompany.Plugin.Guid)",
                "Y4NGZCompany.Plugin.Log?.LogDebug(\"x\");",
                "var x = (Plugin.Instance);",
            };

            string[] mustNotMatch =
            {
                "BundyPlugin.Log.LogInfo(\"x\");",
                "Y4NGZCompany.Bootstrap.BundyPlugin.Log?.LogInfo(\"x\");",
                "ShipSystemsPlugin.Initialize(config, logger, harmony, isolate);",
                "MonitorTakeoverPlugin.Initialize(config, logger, harmony, isolate);",
                "CorePlugin.Log.LogInfo(\"x\");",
                // The members are named exactly; a different one is not this check's business.
                "Plugin.Version",
            };

            foreach (string line in mustMatch)
            {
                Assert(pattern.IsMatch(line),
                    $"The plugin-type pattern must match '{line.Trim()}'. Missing the qualified "
                    + "form is how five real cross-boundary references hid behind a green check.");
            }

            foreach (string line in mustNotMatch)
            {
                Assert(!pattern.IsMatch(line),
                    $"The plugin-type pattern must NOT match '{line.Trim()}'. An identifier "
                    + "ending in 'Plugin' is a different type and a false positive here would "
                    + "make the check unusable.");
            }
        }

        /// <summary>
        /// The three feature projects, paired with the assembly each one builds.
        ///
        /// <para>#614 task 3.1 is where this became a real mapping instead of an aspiration. Before
        /// Wave 2 there was one project directory and a table pretending it was three; after Wave 3
        /// each feature's sources are physically under the project that compiles them, so the
        /// project root IS the answer for everything that has moved.</para>
        /// </summary>
        private static readonly (string[] Path, string Assembly)[] FeatureProjectRoots =
        {
            (new[] { "src", "Y4NGZCompany" }, "Contracted"),
            (new[] { "src", "Y4NGZShipSystems" }, "ShipSystems"),
            // #666: the terminal/store/upgrade/monitor-row half split out of Ship Systems;
            // its registrations moved with it, so the scan follows.
            (new[] { "src", "Y4NGZTerminalUpgrades" }, "TerminalUpgrades"),
            (new[] { "src", "Y4NGZMonitorTakeover" }, "MonitorTakeover"),
            // #660: the theme/visibility/motion substrate and the first-party player HUD moved
            // into their own plugin; its registrations moved with them, so the scan follows.
            (new[] { "src", "Y4NGZUI" }, "Ui"),
        };

        /// <summary>
        /// The roots the ownership scans read: the three feature projects <em>plus Y4NGZCore</em>.
        ///
        /// <para><b>Why Core is here and not in <see cref="FeatureProjectRoots"/> (#614 task 3.1
        /// follow-up).</b> Core is held to the strictest rule of the four — a file bound for
        /// Y4NGZCore may name no feature's bootstrap and no feature's plugin type at all, because
        /// Y4NGZCore references none of them in either direction and could never compile such a
        /// call. That rule used to be applied through the overrides table, which carried
        /// <c>Experience/UITheme/HudSuppressionRegistry.cs = "Core"</c> while the file still sat
        /// under <c>src/Y4NGZCompany</c>. This task moved that file into <c>src/Y4NGZCore</c> and
        /// deleted the now-inert override — and with the scan enumerating only the three feature
        /// projects, the file stopped being checked by anything. That is a strict loss of
        /// coverage disguised as a simplification, and it is exactly the file the
        /// <see cref="OnlyContractedNamesContractedsPluginType"/> doc comment names as one of the
        /// four original violations ("the worst of the four, since that file moves to Y4NGZCore").
        /// Following the code into Core is the fix; re-adding an override for a file that is
        /// already where it belongs is not.</para>
        ///
        /// <para><b>Deliberately NOT used by <see cref="EveryRegistrationNamesItsOwner"/>.</b> That
        /// check requires every registration's owner to be a FEATURE id, and Core legitimately
        /// registers the module handshake under <see cref="ModuleHarmonyIds.Core"/> — see the note
        /// on that constant for why the handshake must outlive every feature host. Scanning Core
        /// there would fail on correct code.</para>
        /// </summary>
        private static readonly (string[] Path, string Assembly)[] OwnershipScanRoots =
            FeatureProjectRoots
                .Concat(new[] { (Path: new[] { "src", "Y4NGZCore" }, Assembly: "Core") })
                .ToArray();

        /// <summary>
        /// Per-file ownership overrides — the files whose project directory is not yet where the
        /// split plan says they belong.
        ///
        /// <para><b>This table used to be the whole reason the scan was trustworthy, and it is
        /// mostly finished now (#614 task 3.1).</b> Nine of the entries it carried through Waves 1
        /// and 2 have been deleted because the files they described actually moved:
        /// <c>ShipSystems/Takeover/QuotaRolloverPublisher.cs</c> once had to be named Contracted's
        /// while it sat in the takeover's directory — the mistake that made this table necessary,
        /// since it logged through <c>TakeoverBootstrap.Log</c> for a while with no check noticing.
        /// #629 moved it with progression to
        /// <c>src/Y4NGZMonitorTakeover/Core/QuotaRolloverPublisher.cs</c>, where the project root
        /// gives the right answer with no override at all; the four <c>Core/Quota*</c> files and the whole
        /// <c>ShipSystems/Takeover/</c> subtree are in <c>src/Y4NGZMonitorTakeover</c>; and
        /// <c>Experience/UITheme/HudSuppressionRegistry.cs</c> is in <c>src/Y4NGZCore</c>, out of
        /// the feature roots entirely.</para>
        ///
        /// <para>Paths are relative to the feature project root that contains them.</para>
        /// </summary>
        private static readonly Dictionary<string, string> AssemblyOverrides =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // #613 task 2.1: the implementation left for Y4NGZShipSystems - under a
                // DIFFERENT name (ShipSystems/ShipTerminal/RouteCatalogPublisher.cs), because the
                // split plan forbids declaring the same full public type in both assemblies. What
                // is at this path now is the reflection-compatibility facade, which HAS to stay on
                // the Y4NGZCompany assembly object because Y4NGZUpgrades' Lucky-8 resolves it
                // there by assembly scan. The override still earns its place: the project root
                // would answer Contracted anyway, but saying so explicitly is what stops the next
                // reader "fixing" it back to ShipSystems and deleting a companion mod's entry
                // point.
                ["Core/RouteFeatureApi.cs"] = "Contracted",
                ["Core/FacilityFeaturePlacementApi.cs"] = "Contracted",

                // Plan, "Experience/ (18 files) - split three ways": the one file left that is
                // bound for Core and has not moved. It is held to Core's rule — name no feature's
                // bootstrap at all — while it still sits in Contracted's project.
                ["Experience/Diagnostics/LocalInputStateWatchdog.cs"] = "Core",

                // #613's "UiTheme must stay in Y4NGZCompany" override is gone: #660 moved the
                // whole substrate into src/Y4NGZUI, whose project root answers "Ui" with no
                // override, and the frozen reflection surface Upgrades probes is now the
                // delegating facade in Experience/UITheme/LegacyUiThemeProbeSurface.cs — which
                // sits in Contracted's own root, so it needs no override either.
            };

        /// <summary>Every <c>.cs</c> file in the three feature projects.</summary>
        private static IEnumerable<string> FeatureSourceFiles(string root) =>
            SourceFilesUnder(root, FeatureProjectRoots);

        /// <summary>Every <c>.cs</c> file the ownership scans read: the features plus Y4NGZCore.</summary>
        private static IEnumerable<string> OwnershipScanSourceFiles(string root) =>
            SourceFilesUnder(root, OwnershipScanRoots);

        private static IEnumerable<string> SourceFilesUnder(
            string root, (string[] Path, string Assembly)[] roots)
        {
            foreach ((string[] path, string _) in roots)
            {
                string projectRoot = Path.Combine(new[] { root }.Concat(path).ToArray());
                foreach (string file in Directory.EnumerateFiles(projectRoot, "*.cs", SearchOption.AllDirectories))
                {
                    // obj\ holds generated files (IgnoresAccessChecksTo, AssemblyInfo) and bin\
                    // holds nothing but build output; neither is source anyone wrote.
                    string relative = file.Substring(projectRoot.Length).TrimStart(Path.DirectorySeparatorChar, '/')
                        .Replace('\\', '/');
                    if (relative.StartsWith("obj/", StringComparison.Ordinal)
                        || relative.StartsWith("bin/", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    yield return file;
                }
            }
        }

        /// <summary>
        /// Which DLL a file lands in.
        ///
        /// <para>Resolution order is the file's feature project root, then an override for the few
        /// files still sitting in a project that is not their destination. Before #614 task 3.1 it
        /// was the other way round — a table first, then directory heuristics inside one project —
        /// because directory position was not assembly membership. Three waves of extraction have
        /// made it so for everything that has moved.</para>
        ///
        /// <para><c>"Core"</c> is a real answer here, not a placeholder. A file bound for
        /// Y4NGZCore may name no feature's bootstrap at all, so the scan holds it to the
        /// strictest rule.</para>
        /// </summary>
        private static string AssemblyOf(string root, string file)
        {
            // OwnershipScanRoots, so a Y4NGZCore file resolves to "Core" instead of throwing. The
            // override lookup below is keyed on a path relative to the matched project root, and
            // no override names a Core-relative path, so Core always answers "Core".
            foreach ((string[] path, string assembly) in OwnershipScanRoots)
            {
                string projectRoot = Path.Combine(new[] { root }.Concat(path).ToArray());
                if (!file.StartsWith(projectRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    continue;

                string relative = file.Substring(projectRoot.Length).TrimStart(Path.DirectorySeparatorChar, '/')
                    .Replace('\\', '/');

                return AssemblyOverrides.TryGetValue(relative, out string overridden) ? overridden : assembly;
            }

            throw new InvalidOperationException(
                $"AssemblyOf was asked about '{file}', which is in none of the scanned projects. "
                + "Every caller enumerates FeatureSourceFiles or OwnershipScanSourceFiles, so this "
                + "means the enumeration and this lookup have drifted.");
        }

        /// <summary>
        /// Every real registration must name its owner with a <see cref="ModuleHarmonyIds"/>
        /// constant.
        ///
        /// <para><c>ModuleTickRegistry.Add</c> substitutes <c>"&lt;unowned&gt;"</c> for a null or
        /// empty owner rather than throwing — a diagnostic registration must never fail a
        /// feature's startup. That tolerance is right at runtime and useless as a guarantee: an
        /// unowned shutdown would run on whichever of three hosts happened to die first, which
        /// is precisely the failure the owner argument exists to prevent. So the guarantee is
        /// enforced here, where a violation is a failing test rather than a shrug.</para>
        /// </summary>
        private static void EveryRegistrationNamesItsOwner(string root)
        {
            // #613 task 2.1: two roots, not one. Ship Systems' registrations physically moved to
            // src/Y4NGZShipSystems, and a scan that still looked only at src/Y4NGZCompany would
            // have gone quietly from "checks eleven call sites" to "checks nine" while reporting
            // success - which is exactly the shape of failure this suite exists to catch. The
            // guarantee is about every registration in the repository naming its owner, so the
            // scan follows the code rather than the directory it used to be in.
            // #614 task 3.1: three roots now, for the identical reason - Monitor Takeover's
            // registration physically moved to src/Y4NGZMonitorTakeover, and a scan that still
            // looked at only two would have gone from "checks eleven call sites" to "checks ten"
            // while reporting success.
            int checkedSites = 0;

            foreach (string file in FeatureSourceFiles(root))
            {
                string text = File.ReadAllText(file);
                foreach (string call in new[] { "ModuleTickRegistry.RegisterTick(", "ModuleTickRegistry.RegisterTeardown(" })
                {
                    int index = 0;
                    while ((index = text.IndexOf(call, index, StringComparison.Ordinal)) >= 0)
                    {
                        int open = index + call.Length;
                        int close = text.IndexOf(");", open, StringComparison.Ordinal);
                        index = open;
                        if (close < 0)
                            continue;

                        string firstArgument = text.Substring(open, close - open).Split(',')[0].Trim();
                        checkedSites++;
                        Assert(firstArgument.EndsWith("ModuleHarmonyIds.Contracted", StringComparison.Ordinal)
                               || firstArgument.EndsWith("ModuleHarmonyIds.ShipSystems", StringComparison.Ordinal)
                               || firstArgument.EndsWith("ModuleHarmonyIds.TerminalUpgrades", StringComparison.Ordinal)
                               || firstArgument.EndsWith("ModuleHarmonyIds.MonitorTakeover", StringComparison.Ordinal)
                               || firstArgument.EndsWith("ModuleHarmonyIds.Ui", StringComparison.Ordinal),
                            $"{Relative(root, file)}: a registration's first argument must be a "
                            + $"ModuleHarmonyIds constant naming the owning assembly; saw '{firstArgument}'. "
                            + "An unowned registration runs on whichever host dies first.");
                    }
                }
            }

            Assert(checkedSites >= 11,
                $"Expected at least 11 registration call sites (6 ticks + 7 teardowns, less the "
                + $"two the host does not own); found {checkedSites}.");
        }

        /// <summary>
        /// Every override must name a file that exists. An override for a renamed or deleted
        /// file is silently inert — it would stop excluding what it was written to exclude, and
        /// the scan would go on passing while checking the wrong thing.
        /// </summary>
        private static void EveryAssemblyOverrideNamesARealFile(string root)
        {
            // #614 task 3.1: an override path is relative to whichever feature project holds it,
            // so it resolves if it exists under ANY of the three. Anchoring on Y4NGZCompany alone
            // would fail the moment a Ship Systems or Monitor Takeover file needed an override -
            // and, worse, would have kept passing for the six Company-side overrides this task
            // deleted only because their files happened to be gone at the same time.
            foreach (KeyValuePair<string, string> entry in AssemblyOverrides)
            {
                string relative = entry.Key.Replace('/', Path.DirectorySeparatorChar);
                bool found = FeatureProjectRoots.Any(candidate =>
                    File.Exists(Path.Combine(
                        new[] { root }.Concat(candidate.Path).Concat(new[] { relative }).ToArray())));

                Assert(found,
                    $"Ownership override '{entry.Key}' names no existing file in any feature "
                    + "project. A stale override quietly stops applying; delete it or point it at "
                    + "the file's new path.");
            }
        }

        // ------------------------------------------------------------------------ harness

        private static void Fresh()
        {
            ModuleTickRegistry.ResetForTests();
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

        private static void Assert(bool condition, string message)
        {
            if (condition)
                _passes++;
            else
                Fail(message);
        }

        private static void Pass(string message)
        {
            _passes++;
            Console.WriteLine("PASS: " + message);
        }

        private static void Fail(string message)
        {
            _failures++;
            Console.WriteLine("FAIL: " + message);
        }

        /// <summary>Code lines only: a doc comment explaining a seam is not a reference to it.</summary>
        private static IEnumerable<string> CodeLines(string text)
        {
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal)
                    || trimmed.StartsWith("*", StringComparison.Ordinal)
                    || trimmed.StartsWith("/*", StringComparison.Ordinal))
                {
                    continue;
                }

                yield return line;
            }
        }

        private static string Between(string text, string from, string to)
        {
            int start = text.IndexOf(from, StringComparison.Ordinal);
            if (start < 0)
                return string.Empty;
            int end = text.IndexOf(to, start, StringComparison.Ordinal);
            return end < 0 ? text.Substring(start) : text.Substring(start, end - start);
        }

        private static int CountOccurrences(string text, string needle)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += needle.Length;
            }

            return count;
        }

        private static string Read(string root, params string[] parts)
        {
            var all = new List<string> { root };
            all.AddRange(parts);
            return File.ReadAllText(Path.Combine(all.ToArray()));
        }

        private static string Relative(string root, string file) =>
            file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, '/').Replace('\\', '/');

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Y4NGZCompany.slnx")))
                    return directory.FullName;
                directory = directory.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root.");
        }
    }
}
