using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Fuel.Economy;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using Y4NGZCompany.ShipSystems.Upgrades.FuelEfficiency;
using Y4NGZCompany.Tests.ShipLayoutRegression;
using static Checks;

internal static class Program
{
    private static readonly (string Name, Action Run)[] Rows =
    {
        ("QuoteBeforeAffordability", QuoteBeforeAffordability),
        ("LandingChargesHeldQuoteOnce", LandingChargesHeldQuoteOnce),
        ("TierApplyRemovalIsDeterministic", TierApplyRemovalIsDeterministic),
        ("DisabledPathsPreserveBaseCosts", DisabledPathsPreserveBaseCosts),
        ("ComponentsRoundIndependently", ComponentsRoundIndependently),
        ("ZeroAndExemptRoutesStayFree", ZeroAndExemptRoutesStayFree),
        ("ClientQuoteMatchesHostWithoutDebit", ClientQuoteMatchesHostWithoutDebit),
        ("ClientUsesHostEnabledOffer", ClientUsesHostEnabledOffer),
        ("ClientSessionInvalidatesLocalEffects", RefitEffectLifecycleChecks.ClientSessionInvalidatesLocalEffects),
        ("ClientFuelStateBeforeRefitsUsesBaseQuote", ClientFuelStateBeforeRefitsUsesBaseQuote),
        ("QuoteReattachesEffectiveLevel", QuoteReattachesEffectiveLevel),
        ("LayoutRebuildSuspendsThenRestoresDiscount", LayoutRebuildSuspendsThenRestoresDiscount),
        ("TeardownCannotResurrectModifier", TeardownCannotResurrectModifier),
        ("OrbitAndQuotaClearPendingCharge", OrbitAndQuotaClearPendingCharge),
        ("SkippedRolloverKeepsFuelAndReservation", SkippedRolloverKeepsFuelAndReservation),
        ("MoonsConsumerUsesDiscountedQuote", MoonsConsumerUsesDiscountedQuote),
        ("FuelOnlyTravelKeepsFuelCosts", FuelOnlyTravelKeepsFuelCosts),
        ("FuelOnlyTravelFreesTheMoonsPageCredits", FuelOnlyTravelFreesTheMoonsPageCredits),
        ("ReadoutEndsAtDiscountedDebit", ReadoutEndsAtDiscountedDebit),
        ("FuelUpgradePricesAndLevelBounds", FuelUpgradePricesAndLevelBounds),
        ("ConstellationCfgDuplicatesAndKeysPerCaller", ConstellationCfgChecks.DuplicatesAndKeysPerCaller),
    };

    private static int Main(string[] args)
    {
        string selected = null;
        if (args.Length == 2 && args[0] == "--row") selected = args[1];
        else if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: FuelEfficiencyRegression [--row NAME]");
            return 2;
        }

        int ran = 0, failed = 0;
        foreach ((string name, Action run) in Rows)
        {
            if (selected != null && !string.Equals(selected, name, StringComparison.Ordinal)) continue;
            ran++;
            try
            {
                run();
                Console.WriteLine("PASS: " + name);
            }
            catch (Exception error)
            {
                failed++;
                Console.Error.WriteLine("FAIL: " + name + ": " + error.Message);
            }
        }
        if (ran == 0)
        {
            Console.Error.WriteLine("Unknown fuel efficiency row: " + selected);
            return 2;
        }
        Console.WriteLine($"FuelEfficiencyRegression: {ran - failed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static void QuoteBeforeAffordability()
    {
        using var world = new FuelWorld(2, 64f);
        ShipFuelQuote quote = world.Quote();
        Equal(40f, quote.EntryFuelCost, "entry after level 2 cut");
        Equal(24f, quote.MoonFuelCost, "moon after level 2 cut");
        Equal(64f, quote.TotalFuelCost, "discounted route total");
        Require(quote.IsAffordable, "64-unit tank must afford the discounted 64-unit route");
        Equal(0f, quote.FuelAfterRoute, "discounted remaining fuel");
        Require(world.Reserve(out _), "64-unit route must reserve against 64 available");
        Equal(64f, world.Controller.Fuel, "reservation must not debit fuel");

        world.Controller.CancelReservedFuelRoute();
        world.Controller.SetFuelInput(63f);
        Require(!world.Reserve(out quote), "63-unit tank must reject the discounted route");
        Equal(64f, quote.TotalFuelCost, "unaffordable quote retains its discounted cost");
        Require(!world.Controller.HasReservation, "rejected route must leave no pending charge");
        Equal(63f, world.Controller.Fuel, "rejected route must not debit fuel");
    }

    private static void LandingChargesHeldQuoteOnce()
    {
        using var world = new FuelWorld(2);
        Require(world.Reserve(out ShipFuelQuote quote), "discounted route must reserve");
        Equal(64f, quote.TotalFuelCost, "reserved quote");
        Equal(64f, world.Controller.ReservedRouteFuel, "hold must contain the discounted quote");
        Equal(100f, world.Controller.Fuel, "hold leaves the visible tank full");
        Require(world.Reserve(out _), "repeated reservation remains accepted");
        Require(world.Controller.CommitReservedFuelRouteIndex(1), "route acknowledgement retains the hold");
        Equal(100f, world.Controller.Fuel, "acknowledgement must not debit fuel");

        // A price change in flight cannot replace the amount already authorized.
        world.SetLevel(3);
        world.Land();
        Equal(36f, world.Controller.Fuel, "landing must debit held 64 rather than reprice at level 3");
        Equal(0f, world.Controller.ReservedRouteFuel, "landing consumes the hold");
        Require(!world.Controller.HasReservation, "landing clears the route identity");
        world.Controller.OnShipLanded();
        Equal(36f, world.Controller.Fuel, "duplicate landing notification must not charge twice");
        world.Controller.CancelReservedFuelRoute();
        Equal(36f, world.Controller.Fuel, "cancel after landing must not refund the spent fuel");
    }

    private static void TierApplyRemovalIsDeterministic()
    {
        using var world = new FuelWorld(0);
        int[] levels = { 0, 1, 2, 3, 2, 0, 3, 0 };
        float[] totals = { 80f, 72f, 64f, 56f, 64f, 80f, 56f, 80f };
        for (int i = 0; i < levels.Length; i++)
        {
            world.SetLevel(levels[i]);
            world.Apply();
            world.Apply();
            // Exercise Apply itself before PrepareForQuote has a chance to reconcile it.
            float entry = 50f, moon = 30f;
            world.Effect.ModifyFuelCosts(ref entry, ref moon);
            Equal(totals[i], entry + moon, "repeated Apply/removal at level " + levels[i]);
            Equal(totals[i], world.Quote().TotalFuelCost, "quote after level transition " + levels[i]);
        }
    }

    private static void DisabledPathsPreserveBaseCosts()
    {
        using var world = new FuelWorld(0);
        MoonFuelCatalogue.EntryCost = 50.25f;
        MoonFuelCatalogue.MoonCost = 30.125f;
        ShipFuelQuote unowned = world.Quote();
        Equal(50.25f, unowned.EntryFuelCost, "unowned entry must not be rounded");
        Equal(30.125f, unowned.MoonFuelCost, "unowned moon must not be rounded");
        ShipSystemsBootstrap.FuelEfficiencyEnabled.Value = false;
        world.SetLevel(3);
        ShipFuelQuote disabled = world.Quote();
        Equal(80.375f, disabled.TotalFuelCost, "disabled owned upgrade preserves raw prices");
        Require(world.Reserve(out _), "disabled upgrade still uses the ordinary reservation path");
        world.Land();
        Equal(19.625f, world.Controller.Fuel, "disabled upgrade lands at the ordinary base cost");

        ShipSystemsBootstrap.FuelSystemEnabled.Value = false;
        disabled = world.Quote();
        Require(!disabled.FuelSystemAvailable, "disabled fuel system remains unavailable");
        Require(disabled.IsAffordable, "disabled fuel system does not gate routes");
        Equal(0f, disabled.TotalFuelCost, "disabled fuel system produces no charge");
        Require(world.Reserve(out _), "disabled fuel system bypasses reservation");
        world.Controller.OnShipLanded();
        Equal(19.625f, world.Controller.Fuel, "disabled fuel system does not debit");
        Require(!world.Controller.HasReservation, "disabled fuel system creates no hold");
    }

    private static void ComponentsRoundIndependently()
    {
        using var world = new FuelWorld(2);
        MoonFuelCatalogue.EntryCost = 3.125f;
        MoonFuelCatalogue.MoonCost = 3.125f;
        ShipFuelQuote quote = world.Quote();
        Equal(3f, quote.EntryFuelCost, "entry midpoint rounds to nearest away from zero");
        Equal(3f, quote.MoonFuelCost, "moon midpoint rounds to nearest away from zero");
        Equal(6f, quote.TotalFuelCost, "components round before summing, not summed then rounded to 5");
        MoonFuelCatalogue.EntryCost = 0.5f;
        MoonFuelCatalogue.MoonCost = 1.875f;
        quote = world.Quote();
        Equal(0f, quote.EntryFuelCost, "sub-unit entry below midpoint may round to zero");
        Equal(2f, quote.MoonFuelCost, "positive midpoint rounds up");
        MoonFuelCatalogue.EntryCost = 0f;
        MoonFuelCatalogue.MoonCost = 1f;
        world.SetLevel(3);
        quote = world.Quote();
        Equal(0f, quote.EntryFuelCost, "zero component remains zero");
        Equal(1f, quote.MoonFuelCost, "one-unit base component stays at least one");
        Equal(1f, FuelEfficiencyRules.ApplyCut(1f, 90), "rounding helper's minimum whole-unit cost");
    }

    private static void ZeroAndExemptRoutesStayFree()
    {
        using var world = new FuelWorld(3);
        ShipFuelQuote company = world.Controller.GetServerRouteQuote(3);
        Equal(0f, company.TotalFuelCost, "Company route stays free");
        ShipFuelQuote emergency = world.Controller.GetServerRouteQuote(2);
        Equal(0f, emergency.EntryFuelCost, "emergency route does not gain an entry charge");
        Equal(0f, emergency.MoonFuelCost, "free emergency moon stays free");
        MoonFuelCatalogue.Blacklisted = true;
        Equal(0f, world.Quote().TotalFuelCost, "blacklisted route stays free");
        MoonFuelCatalogue.Blacklisted = false;
        MoonFuelCatalogue.EntryCost = 0f;
        MoonFuelCatalogue.MoonCost = 0f;
        Require(world.Reserve(out ShipFuelQuote zero), "zero-price route can reserve");
        Equal(0f, zero.TotalFuelCost, "zero price stays zero");
        Require(world.Controller.HasReservation, "zero-price route retains its accepted route identity");
        world.Land();
        Equal(100f, world.Controller.Fuel, "zero-price landing spends nothing");
        Require(!world.Controller.HasReservation, "zero-price landing still consumes its hold");
    }

    private static void ClientQuoteMatchesHostWithoutDebit()
    {
        using var world = new FuelWorld(2);
        ShipFuelQuote host = world.Quote();
        Require(world.Reserve(out _), "host route must reserve before publishing state");
        object[] snapshot = world.Controller.SentFuelStates[world.Controller.SentFuelStates.Count - 1];
        NetworkManager.Singleton.IsServer = false;
        world.Controller.ReceiveFuelState(NetworkManager.ServerClientId, snapshot);
        world.Land();
        Equal(100f, world.Controller.Fuel, "losing authority before landing must not debit a held route");
        Equal(64f, world.Controller.ReservedRouteFuel, "non-host landing cannot consume an existing hold");
        world.BecomeClient(snapshot);
        StartOfRound.Instance.currentLevelID = 0;
        StartOfRound.Instance.currentLevel = StartOfRound.Instance.levels[0];
        ShipSystemsBootstrap.FuelEfficiencyEnabled.Value = false; // Client local config is not policy.
        ShipFuelQuote client = world.Quote();
        Equal(64f, client.TotalFuelCost, "client level 2 quote must be 64 like the host");
        Equal(host.EntryFuelCost, client.EntryFuelCost, "client entry agrees with host");
        Equal(host.MoonFuelCost, client.MoonFuelCost, "client moon agrees with host");
        Require(client.IsAffordable, "client quote uses discounted affordability");
        Require(world.Controller.TryAuthorizeRouteChangeFromServer(1, out _), "client leaves server authorization to host");
        Require(!world.Controller.HasReservation, "client authorization must not create a host reservation");
        world.Land();
        Equal(100f, world.Controller.Fuel, "client landing notification must not spend host-owned fuel");
        Equal(64f, world.Controller.ReservedRouteFuel, "client does not consume the host's replicated hold");
        Require(world.Controller.SentFuelStates.Count == 0, "client must not publish authoritative fuel state");
    }

    private static void ClientUsesHostEnabledOffer()
    {
        using var world = new FuelWorld(2);
        int[] enabledState = world.EncodeRefitState(hostEnabled: true);
        int[] disabledState = world.EncodeRefitState(hostEnabled: false);
        Require(world.Reserve(out _), "host snapshot must exist");
        object[] snapshot = world.Controller.SentFuelStates[world.Controller.SentFuelStates.Count - 1];
        world.BecomeClient(snapshot, disabledState);
        ShipSystemsBootstrap.FuelEfficiencyEnabled.Value = true;
        Equal(80f, world.Quote().TotalFuelCost, "client must honor host-disabled upgrade despite local enable");
        Equal(2f, world.Command.Ledger.LevelOf(ShipUpgradeId.FuelEfficiency), "host-disabled snapshot preserves client ownership");
        ShipSystemsBootstrap.FuelEfficiencyEnabled.Value = false;
        world.ReceiveRefitState(enabledState);
        Equal(64f, world.Quote().TotalFuelCost, "client must honor host-enabled upgrade despite local disable");
        world.ReceiveRefitState(enabledState);
        Equal(64f, world.Quote().TotalFuelCost, "repeated host snapshot cannot compound the client discount");
        world.ReceiveRefitState(disabledState);
        Equal(80f, world.Quote().TotalFuelCost, "host disable snapshot removes an active client modifier");
        Equal(2f, world.Command.Ledger.LevelOf(ShipUpgradeId.FuelEfficiency), "disabling an active client effect preserves ownership");
    }

    private static void ClientFuelStateBeforeRefitsUsesBaseQuote()
    {
        using var world = new FuelWorld(2, 64f);
        Equal(64f, world.Quote().TotalFuelCost, "offline local save initially supplies its level 2 discount");
        Require(world.Reserve(out _), "offline route must supply the fuel snapshot fixture");
        world.Controller.CancelReservedFuelRoute();
        object[] fuelState = world.Controller.SentFuelStates[world.Controller.SentFuelStates.Count - 1];

        Require(world.EnterClientSession(), "client entry clears the previous authority's ownership");
        Equal(0f, world.Command.Ledger.LevelOf(ShipUpgradeId.FuelEfficiency), "client awaiting refits has no authenticated ownership");
        float entry = 50f, moon = 30f;
        world.Effect.ModifyFuelCosts(ref entry, ref moon);
        Equal(80f, entry + moon, "client entry revokes the cached local discount before FuelState");
        Require(!world.Lifecycle.ClearLedger(), "repeated client invalidation reports an already-empty ledger");

        world.ReceiveFuelState(fuelState);
        ShipFuelQuote pendingRefits = world.Quote();
        Equal(80f, pendingRefits.TotalFuelCost, "FuelState arriving before RefitState must not revive the local discount");
        Require(!pendingRefits.IsAffordable, "64-unit fuel snapshot cannot afford base cost while awaiting refits");
        Equal(80f, world.Quote().TotalFuelCost, "repeated pending-refit quotes stay undiscounted");

        var newHost = new RefitLedger();
        newHost.SetLevel(ShipUpgradeId.FuelEfficiency, 3);
        IReadOnlyList<RefitOffer> offers = RefitPurchaseRules.BuildOffers(
            id => id == ShipUpgradeId.FuelEfficiency, _ => true, _ => 400);
        world.ReceiveRefitState(RefitStateMessage.FromHost(newHost, offers,
            ShipLayoutType.Vanilla, ShipLayoutType.Vanilla, false, false).ToWire());
        Equal(56f, world.Quote().TotalFuelCost, "first refit snapshot applies new host level 3 instead of local level 2");
        Require(world.Quote().IsAffordable, "new host discount controls affordability after its snapshot");
        world.Land();
        Equal(64f, world.Controller.Fuel, "client snapshot transition must not mutate host-owned fuel");
    }

    private static void QuoteReattachesEffectiveLevel()
    {
        foreach (bool client in new[] { false, true })
        {
            using var world = new FuelWorld(2);
            if (client)
            {
                Require(world.Reserve(out _), "host snapshot must precede client controller replacement");
                world.BecomeClient(world.Controller.SentFuelStates[world.Controller.SentFuelStates.Count - 1]);
            }
            Equal(64f, world.Quote().TotalFuelCost, "effect active before fuel controller replacement");
            world.ReplaceFuelController();
            Equal(64f, world.Quote().TotalFuelCost, "new fuel controller inherits the last effective level");
            world.SetHostEnabled(false);
            world.ReplaceFuelController();
            Equal(80f, world.Quote().TotalFuelCost, "new fuel controller cannot restore a disabled owned upgrade");
            Equal(2f, world.Command.Ledger.LevelOf(ShipUpgradeId.FuelEfficiency), "controller replacement does not remove saved ownership");
            world.SetHostEnabled(true);
            Equal(64f, world.Quote().TotalFuelCost, "re-enable lifecycle restores the retained owned level");
        }
    }

    private static void LayoutRebuildSuspendsThenRestoresDiscount()
    {
        foreach (bool client in new[] { false, true })
        {
            using var world = new FuelWorld(2);
            if (client)
            {
                Require(world.Reserve(out _), "host state must precede the client rebuild");
                world.BecomeClient(world.Controller.SentFuelStates[world.Controller.SentFuelStates.Count - 1]);
            }
            Equal(64f, world.Quote().TotalFuelCost, "owned effect is active before rebuild");
            foreach (bool succeeds in new[] { true, false })
            {
                bool result = world.Lifecycle.RunLayoutOperation(() =>
                {
                    Equal(80f, world.Quote().TotalFuelCost, "layout zero pass must suspend the discount");
                    Equal(80f, world.Quote().TotalFuelCost, "repeated quote during rebuild cannot resurrect ledger ownership");
                    return succeeds;
                });
                Require(result == succeeds, "layout operation preserves its result");
                Equal(64f, world.Quote().TotalFuelCost, "layout post-pass restores the owned discount even after failure");
            }
            var expectedFailure = new InvalidOperationException("fixture layout failure");
            try
            {
                world.Lifecycle.RunLayoutOperation(() =>
                {
                    Equal(80f, world.Quote().TotalFuelCost, "throwing rebuild also suspends the discount");
                    throw expectedFailure;
                });
                throw new InvalidOperationException("layout failure must propagate");
            }
            catch (InvalidOperationException failure) when (ReferenceEquals(failure, expectedFailure)) { }
            Equal(64f, world.Quote().TotalFuelCost, "throwing rebuild still restores the discount");

            world.SetHostEnabled(false);
            Equal(80f, world.Quote().TotalFuelCost, "host disable removes the active discount without deleting ownership");
            world.Lifecycle.RunLayoutOperation(() =>
            {
                Equal(80f, world.Quote().TotalFuelCost, "disabled effect stays removed inside rebuild");
                return true;
            });
            Equal(80f, world.Quote().TotalFuelCost, "disabled effect stays removed after rebuild");
            Equal(2f, world.Command.Ledger.LevelOf(ShipUpgradeId.FuelEfficiency), "disabled rebuild retains the saved level");
            world.SetHostEnabled(true);
            Equal(64f, world.Quote().TotalFuelCost, "enabled lifecycle restores the saved discount");
            world.Command.Ledger.Clear();
            world.Apply();
            Equal(80f, world.Quote().TotalFuelCost, "firing or disconnect removes the discount through the empty ledger");
            world.Lifecycle.RunLayoutOperation(() => true);
            Equal(80f, world.Quote().TotalFuelCost, "rebuild after ledger removal cannot resurrect the discount");
        }
    }

    private static void TeardownCannotResurrectModifier()
    {
        using var world = new FuelWorld(2);
        Equal(64f, world.Quote().TotalFuelCost, "effect active before teardown");
        ShipLayoutBootstrap.Registrations.ReleaseAll();
        ShipLayoutBootstrap.Registrations.ReleaseAll();
        world.Apply();
        Equal(80f, world.Quote().TotalFuelCost, "disposed effect cannot resurrect through Apply or quote preparation");
        world.RestartEffect();
        Equal(64f, world.Quote().TotalFuelCost, "fresh session effect can apply the saved level again");
    }

    private static void OrbitAndQuotaClearPendingCharge()
    {
        using var world = new FuelWorld(2);
        Require(world.Reserve(out _), "route reserves before orbit reset");
        world.Controller.OnShipReadyToLand();
        world.Land();
        Equal(100f, world.Controller.Fuel, "orbit reset drops pending charge without a debit or refund");
        StartOfRound.Instance.currentLevelID = 0;
        StartOfRound.Instance.currentLevel = StartOfRound.Instance.levels[0];
        Require(world.Reserve(out _), "next route reserves after orbit reset");
        world.Land();
        Equal(36f, world.Controller.Fuel, "next round still applies the owned discount");
        world.Controller.OnProfitQuotaRolledOver(0, 1);
        Equal(100f, world.Controller.Fuel, "new quota refills the tank");
        Require(!world.Controller.HasReservation, "new quota clears the old reservation");
        StartOfRound.Instance.currentLevelID = 0;
        StartOfRound.Instance.currentLevel = StartOfRound.Instance.levels[0];
        Equal(64f, world.Quote().TotalFuelCost, "new quota preserves the owned discount without compounding it");
    }

    // A SetNewProfitQuota call another mod skipped leaves the count where it was: no refill, the
    // reservation stays and no fuel state is sent. The next real rollover refills as always.
    private static void SkippedRolloverKeepsFuelAndReservation()
    {
        using var world = new FuelWorld(2, 64f);
        Require(world.Reserve(out _), "the 64-unit route reserves before the rollover");
        int sent = world.Controller.SentFuelStates.Count;
        world.Controller.OnProfitQuotaRolledOver(3, 3);
        Equal(64f, world.Controller.Fuel, "A skipped rollover must not refill the tank");
        Require(world.Controller.HasReservation, "a skipped rollover keeps the route reservation");
        Require(world.Controller.SentFuelStates.Count == sent, "a skipped rollover sends no fuel state");

        world.Controller.OnProfitQuotaRolledOver(3, 4);
        Equal(100f, world.Controller.Fuel, "a real rollover refills the tank");
        Require(!world.Controller.HasReservation, "a real rollover clears the reservation");
        Require(world.Controller.SentFuelStates.Count == sent + 1, "a real rollover sends one fuel state");
    }

    private static void MoonsConsumerUsesDiscountedQuote()
    {
        using var world = new FuelWorld(2, 64f);
        var route = new MoonRouteInfo { RouteIndex = 1, Level = StartOfRound.Instance.levels[1] };
        ShipFuelQuote menu = MoonDataProvider.GetRouteFuelQuote(route);
        Equal(40f, menu.EntryFuelCost, "MOONS consumer receives discounted entry");
        Equal(24f, menu.MoonFuelCost, "MOONS consumer receives discounted moon");
        Equal(64f, menu.TotalFuelCost, "MOONS consumer receives the real 64-unit quote");
        Require(menu.IsAffordable, "MOONS pre-check must not reject a route the discounted gate permits");
        // Rendering is intentionally not stubbed or asserted here; live S4 verifies the figure.
    }

    // #1904 D7: Fuel Only Travel frees a route's credits only. Its fuel quote, the fuel gate, the
    // hold and the landing charge stay a priced route's, on the host and on a client.
    private static void FuelOnlyTravelKeepsFuelCosts()
    {
        const string row = "[1904-S1-F7] ";
        using var world = new FuelWorld(2);
        ShipFuelQuote priced = world.Quote();
        ShipSystemsBootstrap.FuelOnlyTravel.Value = true;
        try
        {
            Require(world.Controller.FuelOnlyTravelActive, row + "the host's setting must free this route's credits");
            ShipFuelQuote free = world.Quote();
            Equal(priced.EntryFuelCost, free.EntryFuelCost, row + "a free route keeps its entry fuel");
            Equal(priced.MoonFuelCost, free.MoonFuelCost, row + "a free route keeps its moon fuel");
            Equal(64f, free.TotalFuelCost, row + "a free route keeps its fuel total");
            ShipFuelQuote menu = MoonDataProvider.GetRouteFuelQuote(
                new MoonRouteInfo { RouteIndex = 1, Level = StartOfRound.Instance.levels[1] });
            Equal(64f, menu.TotalFuelCost, row + "the MOONS page quotes a free route's full fuel");

            world.Controller.SetFuelInput(63f);
            Require(!world.Reserve(out _), row + "a free route still needs the fuel to fly");
            world.Controller.SetFuelInput(100f);
            Require(world.Reserve(out _), row + "a free route reserves its fuel");
            Equal(64f, world.Controller.ReservedRouteFuel, row + "a free route holds its full fuel");
            object[] snapshot = world.Controller.SentFuelStates[world.Controller.SentFuelStates.Count - 1];
            world.Land();
            Equal(36f, world.Controller.Fuel, row + "a free route spends its fuel on landing");

            world.BecomeClient(snapshot);
            StartOfRound.Instance.currentLevelID = 0;
            StartOfRound.Instance.currentLevel = StartOfRound.Instance.levels[0];
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false; // A client's own setting is not policy.
            Require(world.Controller.FuelOnlyTravelActive, row + "a client follows the host's free routes");
            Equal(64f, world.Quote().TotalFuelCost, row + "a client quotes a free route's full fuel like the host");
        }
        finally
        {
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false;
        }
    }

    // #1904 D7: the MOONS page lists every route at the price MoonDataProvider resolves it with.
    // While Fuel Only Travel is on that is 0 credits; off, the confirm node's own price.
    private static void FuelOnlyTravelFreesTheMoonsPageCredits()
    {
        const string row = "[1904-S1-F8] ";
        using var world = new FuelWorld(2);
        int[] prices = { 10, 100, 200, 300 };
        string[] words = { "home", "target", "experimentation", "gordion" };
        var nouns = new CompatibleNoun[prices.Length];
        for (int i = 0; i < nouns.Length; i++)
        {
            nouns[i] = new CompatibleNoun
            {
                noun = new TerminalKeyword { word = words[i] },
                result = new TerminalNode { buyRerouteToMoon = i, itemCost = prices[i] },
            };
        }

        Terminal terminal = Terminal.Instance;
        terminal.terminalNodes = new TerminalNodesList
        {
            allKeywords = new[] { new TerminalKeyword { isVerb = true, word = "route", compatibleNouns = nouns } },
        };
        try
        {
            RequireMoonsPagePrices(terminal, prices, row + "an inactive setting must list every route at its price");
            ShipSystemsBootstrap.FuelOnlyTravel.Value = true;
            Require(world.Controller.FuelOnlyTravelActive, row + "the host's setting must be active");
            RequireMoonsPagePrices(terminal, new int[prices.Length], row + "an active setting must list every route at 0 credits");
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false;
            RequireMoonsPagePrices(terminal, prices, row + "turning the setting off must list every route at its price again");
        }
        finally
        {
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false;
        }
    }

    private static void RequireMoonsPagePrices(Terminal terminal, int[] expected, string reason)
    {
        List<ConstellationInfo> page = MoonDataProvider.BuildConstellations(terminal, out _, forMoonsPage: true);
        var seen = new Dictionary<int, int>();
        foreach (ConstellationInfo constellation in page)
            foreach (MoonRouteInfo route in constellation.Routes)
                seen[route.RouteIndex] = route.Price;
        Equal(expected.Length, seen.Count, reason + ": the page must list every route");
        for (int i = 0; i < expected.Length; i++)
            Equal(expected[i], seen[i], reason + " (route " + i + ")");
    }

    private static void ReadoutEndsAtDiscountedDebit()
    {
        using var world = new FuelWorld(2);
        var animation = new FuelReadoutAnimation();
        Equal(100f, animation.Sample(world.Controller.Fuel, world.Controller.FuelCapacity, 0f), "initial readout");
        Require(world.Reserve(out _), "route reserves for readout scenario");
        Equal(100f, animation.Sample(world.Controller.Fuel, world.Controller.FuelCapacity, 0.5f), "hold does not count the readout down");
        world.Land();
        for (int value = 99; value >= 36; value--)
        {
            float now = 1f + (99 - value) * 0.04f;
            Equal(value, animation.Sample(world.Controller.Fuel, world.Controller.FuelCapacity, now), "readout step " + value);
        }
        Equal(36f, animation.Sample(world.Controller.Fuel, world.Controller.FuelCapacity, 10f), "readout stops at the discounted debit endpoint");
    }

    private static void FuelUpgradePricesAndLevelBounds()
    {
        var id = (ShipUpgradeId)7;
        Require(ShipUpgradeCatalog.TryGet(id, out ShipUpgradeDefinition definition), "wire/save id 7 must identify the fuel upgrade");
        Equal(125f, RefitPricing.PriceFor(definition, 125, 0, 1), "level 1 quote multiplier");
        Equal(200f, RefitPricing.PriceFor(definition, 125, 1, 2), "level 2 quote multiplier");
        Equal(300f, RefitPricing.PriceFor(definition, 125, 2, 3), "level 3 quote multiplier");
        Equal(400f, RefitPricing.PriceFor(definition, definition.DefaultPrice, 0, 1), "default level 1 price");
        Equal(640f, RefitPricing.PriceFor(definition, definition.DefaultPrice, 1, 2), "default level 2 price");
        Equal(960f, RefitPricing.PriceFor(definition, definition.DefaultPrice, 2, 3), "default level 3 price");
        var ledger = new RefitLedger();
        for (int level = 1; level <= 3; level++)
        {
            Require(ledger.SetLevel(id, level), "fuel level " + level + " must be accepted");
            Equal(level, ledger.LevelOf(id), "ledger stores fuel level " + level);
        }
        Require(!ledger.SetLevel(id, 4), "fuel level 4 must be refused");
        Require(!ledger.SetLevel(id, -1), "negative fuel level must be refused");
        Equal(3f, ledger.LevelOf(id), "invalid levels cannot alter ownership");
        Require(ledger.SetLevel(id, 0), "level zero removes fuel ownership");
        Equal(0f, ledger.LevelOf(id), "level zero removal is observable");
    }

    private static void Equal(float expected, float actual, string rule)
    {
        if (float.IsNaN(actual) || Math.Abs(expected - actual) > 0.0001f)
            throw new InvalidOperationException($"{rule}: expected {expected}, got {actual}");
    }

    private sealed class FuelWorld : IDisposable
    {
        internal ShipSystemsController Controller;
        internal readonly ShipCommandController Command;
        internal FuelEfficiencyEffect Effect;
        internal readonly RefitEffectLifecycle Lifecycle;
        private RefitStateMessage _hostRefitState;
        private object[] _hostFuelState;
        private bool _host = true;

        internal FuelWorld(int level, float fuel = 100f)
        {
            ShipLayoutBootstrap.Registrations.ReleaseAll();
            RefitEffects.Clear();
            FuelRouteConstellationIndexCache.Clear();
            NetworkManager.Singleton = new NetworkManager();
            ShipSystemsBootstrap.Enabled.Value = true;
            ShipSystemsBootstrap.FuelSystemEnabled.Value = true;
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false;
            ShipSystemsBootstrap.FuelEfficiencyEnabled.Value = true;
            ShipSystemsBootstrap.FuelTankSize.Value = 100f;
            ShipSystemsBootstrap.EmergencyMoonFuelCost.Value = 0f;
            MoonFuelCatalogue.EntryCost = 50f;
            MoonFuelCatalogue.MoonCost = 30f;
            MoonFuelCatalogue.Blacklisted = false;
            Time.realtimeSinceStartup = 0f;
            Time.unscaledTime = 0f;
            Terminal.Instance = new Terminal();
            RoundManager.Instance = new RoundManager();
            var levels = new[]
            {
                new SelectableLevel { levelID = 10, PlanetName = "Home", riskLevel = "B" },
                new SelectableLevel { levelID = 20, PlanetName = "Target", riskLevel = "B" },
                new SelectableLevel { levelID = 30, PlanetName = "41 Experimentation", riskLevel = "B" },
                new SelectableLevel { levelID = 40, PlanetName = "71 Gordion", riskLevel = "Safe" },
            };
            StartOfRound.Instance = new StartOfRound { levels = levels, currentLevelID = 0, currentLevel = levels[0] };
            ShipFuelConstellationMap.Names.Clear();
            ShipFuelConstellationMap.Names.Add(0, "Origin");
            ShipFuelConstellationMap.Names.Add(1, "Destination");
            ShipFuelConstellationMap.Names.Add(2, "Destination");
            ShipFuelConstellationMap.Names.Add(3, "Company");
            Controller = new ShipSystemsController();
            ShipSystemsController.Instance = Controller;
            Controller.SetFuelInput(fuel);
            Command = new ShipCommandController();
            ShipCommandController.Instance = Command;
            Lifecycle = new RefitEffectLifecycle(Command.Ledger, IsOfferedByHost,
                () => new RefitEffectContext(_host, null, null, ShipLayoutType.Vanilla));
            Command.RefreshEffects = Apply;
            RestartEffect();
            SetLevel(level);
        }

        internal void SetLevel(int level)
        {
            Command.Ledger.SetLevel(ShipUpgradeId.FuelEfficiency, level);
            Apply();
        }
        internal void Apply() => Lifecycle.AfterLedgerChange(null);
        private bool IsOfferedByHost(ShipUpgradeId id) => _host
            ? id == ShipUpgradeId.FuelEfficiency && ShipSystemsBootstrap.FuelEfficiencyEnabled.Value
            : _hostRefitState != null && _hostRefitState.TryGetOffer(id, out _);
        internal void SetHostEnabled(bool enabled)
        {
            if (_host)
            {
                ShipSystemsBootstrap.FuelEfficiencyEnabled.Value = enabled;
                Apply();
            }
            else
            {
                ReceiveRefitState(EncodeRefitState(enabled));
            }
        }
        internal int[] EncodeRefitState(bool hostEnabled)
        {
            IReadOnlyList<RefitOffer> offers = RefitPurchaseRules.BuildOffers(
                id => id == ShipUpgradeId.FuelEfficiency && hostEnabled, _ => true, _ => 400);
            return RefitStateMessage.FromHost(Command.Ledger, offers,
                ShipLayoutType.Vanilla, ShipLayoutType.Vanilla, false, false).ToWire();
        }
        internal void ReceiveRefitState(int[] wire)
        {
            Require(RefitStateMessage.TryFromWire(wire, out _hostRefitState), "host refit snapshot must decode");
            Command.Ledger.ReplaceWith(_hostRefitState.Owned);
            Apply();
        }
        internal void RestartEffect()
        {
            RefitEffects.Clear();
            Effect = new FuelEfficiencyEffect();
            RefitEffects.Register(Effect);
            Apply();
        }
        internal ShipFuelQuote Quote() => Controller.GetServerRouteQuote(1);
        internal bool Reserve(out ShipFuelQuote quote) => Controller.TryReserveFuelForRoute(
            new ShipFuelRouteRequest(1, 20, "Target", "B", "destination", "Destination", false), new[] { 1 }, out quote);
        internal void Land()
        {
            StartOfRound.Instance.currentLevelID = 1;
            StartOfRound.Instance.currentLevel = StartOfRound.Instance.levels[1];
            StartOfRound.Instance.shipHasLanded = true;
            Controller.OnShipLanded();
        }
        internal bool EnterClientSession()
        {
            _host = false;
            _hostRefitState = null;
            _hostFuelState = null;
            NetworkManager.Singleton = new NetworkManager { IsServer = false };
            // Exercise the production invalidation operation without recreating the effect.
            // The Unity command controller's invocation remains a source-review boundary.
            return Lifecycle.ClearLedger();
        }
        internal void ReceiveFuelState(object[] state)
        {
            _hostFuelState = state;
            Controller.ReceiveFuelState(NetworkManager.ServerClientId, state);
        }
        internal void BecomeClient(object[] hostFuelSnapshot, int[] hostRefitSnapshot = null)
        {
            int[] refits = hostRefitSnapshot ?? EncodeRefitState(ShipSystemsBootstrap.FuelEfficiencyEnabled.Value);
            EnterClientSession();
            Controller = new ShipSystemsController();
            ShipSystemsController.Instance = Controller;
            ReceiveFuelState(hostFuelSnapshot);
            // Exercise the production codec, ledger and effect lifecycle, not Unity's
            // command-controller receive handler or actual Netcode delivery.
            ReceiveRefitState(refits);
        }
        internal void ReplaceFuelController()
        {
            float fuel = Controller.Fuel;
            Controller = new ShipSystemsController();
            ShipSystemsController.Instance = Controller;
            if (_host)
                Controller.SetFuelInput(fuel);
            else
                Controller.ReceiveFuelState(NetworkManager.ServerClientId, _hostFuelState);
        }
        public void Dispose()
        {
            ShipLayoutBootstrap.Registrations.ReleaseAll();
            RefitEffects.Clear();
            ShipSystemsController.Instance = null;
            ShipCommandController.Instance = null;
            StartOfRound.Instance = null;
            RoundManager.Instance = null;
            Terminal.Instance = null;
            NetworkManager.Singleton = null;
        }
    }
}
