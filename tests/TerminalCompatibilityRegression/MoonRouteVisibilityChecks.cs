using System;
using System.Collections.Generic;
using System.Linq;
using Dawn;
using LethalLevelLoader;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    // #1760 D2: MoonRouteVisibility is the single predicate behind MoonDataProvider.DiscoverRoutes, the
    // list the MOONS page (through BuildConstellations) draws from.
    // It runs unchanged here: the type-name scan finds this project's LethalLevelLoader.LevelManager
    // stub, which mirrors LLL 1.7.12's public members, and the Dawn stubs mirror DawnLib 0.9.25's.
    // The DiscoverRoutes wiring itself is MoonsColumnRows' [1760-D2-R7] row against the real DLL.
    internal static class MoonRouteVisibilityChecks
    {
        internal static void Run()
        {
            Func<SelectableLevel, RouteHiders> previousOverride = MoonRouteVisibility.IsHiddenOverrideForTests;
            MoonRouteVisibility.IsHiddenOverrideForTests = null;
            ResetSpecialMoonRule();
            try
            {
                LllHidesOnlyHiddenRoutesAndLockedStayListed();
                LllRemovedRouteIsHiddenUnlessDawnNative();
                UnknownLevelFailsOpenAndLogsOnce();
                DawnHidesOnlyHiddenPurchaseResults();
                DawnThrowingPredicateFailsOpenAndLogsOnce();
                OverrideSeamAnswersInPlaceOfBothOwners();
                ThrowingLllFlagFailsOpenAndLogsOnce();
                SpecialRouteLllHiddenIsKept();
                SpecialRouteDawnHiddenOrRemovedIsDropped();
                HiddenNormalRouteIsDropped();
                HidersNameEveryOwnerThatFired();
            }
            finally
            {
                LevelManager.Levels.Clear();
                ResetSpecialMoonRule();
                MoonRouteVisibility.IsHiddenOverrideForTests = previousOverride;
            }
        }

        private static void LllHidesOnlyHiddenRoutesAndLockedStayListed()
        {
            const string row = "[1760-D2-R1 LllHidesOnlyHiddenRoutesAndLockedStayListed]";
            LevelManager.Levels.Clear();
            SelectableLevel hidden = Register("Hidden Moon", new ExtendedLevel { IsRouteHidden = true });
            SelectableLevel locked = Register("Locked Moon", new ExtendedLevel { IsRouteLocked = true });
            SelectableLevel plain = Register("Plain Moon", new ExtendedLevel());

            Assert(Hidden(hidden), row + " IsRouteHidden hides the route");
            Equal(RouteHiders.LevelLoaderHidden, MoonRouteVisibility.GetHiders(hidden), row + " IsRouteHidden is reported as LevelLoaderHidden");
            Assert(!Hidden(locked), row + " A locked route stays listed: the route attempt shows LLL's denial");
            Assert(!Hidden(plain), row + " An ordinary route stays listed");
            Assert(!Hidden(null), row + " A null level is not hidden");

            LevelManager.Levels[hidden].IsRouteHidden = false;
            Assert(!Hidden(hidden), row + " The flag is read each time: clearing it lists the route again");
        }

        private static void LllRemovedRouteIsHiddenUnlessDawnNative()
        {
            const string row = "[1760-D2-R2 LllRemovedRouteIsHiddenUnlessDawnNative]";
            LevelManager.Levels.Clear();
            SelectableLevel external = Register("External Moon", new ExtendedLevel { IsRouteRemoved = true, ContentType = ContentType.External });
            SelectableLevel custom = Register("Custom Moon", new ExtendedLevel { IsRouteRemoved = true, ContentType = ContentType.Custom });
            SelectableLevel vanilla = Register("Vanilla Moon", new ExtendedLevel { IsRouteRemoved = true, ContentType = ContentType.Vanilla });
            SelectableLevel keptCustom = Register("Kept Custom", new ExtendedLevel { IsRouteRemoved = false, ContentType = ContentType.Custom });

            Assert(!Hidden(external),
                row + " LLL flags every DawnLib-native External moon as removed to hand routing over, so it stays listed");
            Assert(Hidden(custom), row + " A removed route of LLL's own custom content is hidden");
            Assert(Hidden(vanilla), row + " A removed vanilla route is hidden");
            Assert(!Hidden(keptCustom), row + " Custom content that is not removed stays listed");
        }

        private static void UnknownLevelFailsOpenAndLogsOnce()
        {
            const string row = "[1760-D2-R3 UnknownLevelFailsOpenAndLogsOnce]";
            LevelManager.Levels.Clear();
            var unknown = new SelectableLevel { PlanetName = "Unregistered Rock" };

            Assert(!Hidden(unknown), row + " A level LLL has no ExtendedLevel for stays listed");
            Assert(!Hidden(unknown), row + " ... on every call");
            Equal(1, TerminalBootstrap.Log.Infos.Count(info => info.Contains("no ExtendedLevel", StringComparison.Ordinal)),
                row + " The fail-open reason is logged once, not once per catalogue build");
        }

        private static void DawnHidesOnlyHiddenPurchaseResults()
        {
            const string row = "[1760-D2-R4 DawnHidesOnlyHiddenPurchaseResults]";
            LevelManager.Levels.Clear();
            SelectableLevel hidden = DawnLevel("Dawn Hidden", new ConstantTerminalPredicate(new TerminalPurchaseResult.HiddenPurchaseResult()));
            SelectableLevel failed = DawnLevel("Dawn Failed", new ConstantTerminalPredicate(new TerminalPurchaseResult.FailedPurchaseResult()));
            SelectableLevel success = DawnLevel("Dawn Success", new ConstantTerminalPredicate(new TerminalPurchaseResult.SuccessPurchaseResult()));
            SelectableLevel noPredicate = DawnLevel("Dawn Open", predicate: null);
            var noInfo = new SelectableLevel { PlanetName = "Dawn Unknown" };

            Assert(Hidden(hidden), row + " HiddenPurchaseResult hides the route");
            Assert(!Hidden(failed), row + " FailedPurchaseResult is a locked route: it stays listed");
            Assert(!Hidden(success), row + " A purchasable route stays listed");
            Assert(!Hidden(noPredicate), row + " A moon without a purchase predicate stays listed");
            Assert(!Hidden(noInfo), row + " A moon without DawnInfo stays listed");
        }

        private static void DawnThrowingPredicateFailsOpenAndLogsOnce()
        {
            const string row = "[1760-D2-R5 DawnThrowingPredicateFailsOpenAndLogsOnce]";
            LevelManager.Levels.Clear();
            SelectableLevel throwing = DawnLevel("Dawn Throws", new ThrowingPredicate());

            Assert(!Hidden(throwing), row + " A predicate that throws leaves the route listed");
            Assert(!Hidden(throwing), row + " ... on every call");
            Equal(1, TerminalBootstrap.Log.Infos.Count(info => info.Contains("purchase predicate unreadable", StringComparison.Ordinal)),
                row + " The failure is logged once");
        }

        private static void OverrideSeamAnswersInPlaceOfBothOwners()
        {
            const string row = "[1760-D2-R6 OverrideSeamAnswersInPlaceOfBothOwners]";
            LevelManager.Levels.Clear();
            SelectableLevel hiddenByOwner = Register("Owner Hidden", new ExtendedLevel { IsRouteHidden = true });
            SelectableLevel listedByOwner = Register("Owner Listed", new ExtendedLevel());
            try
            {
                MoonRouteVisibility.IsHiddenOverrideForTests = level => level == listedByOwner ? RouteHiders.DawnHidden : RouteHiders.None;
                Assert(Hidden(listedByOwner) && !Hidden(hiddenByOwner),
                    row + " An installed override decides instead of LethalLevelLoader and DawnLib");
                Assert(!Hidden(null), row + " A null level is never hidden, override or not");
                Assert(MoonRouteVisibility.IsDropped(listedByOwner, "owner", out RouteHiders hiders) && hiders == RouteHiders.DawnHidden,
                    row + " The drop decision runs on the override's answer too");
            }
            finally
            {
                MoonRouteVisibility.IsHiddenOverrideForTests = null;
            }
            Assert(Hidden(hiddenByOwner) && !Hidden(listedByOwner),
                row + " Clearing the override restores the owners' answers");
        }

        private static void ThrowingLllFlagFailsOpenAndLogsOnce()
        {
            const string row = "[1760-D2-R8 ThrowingLllFlagFailsOpenAndLogsOnce]";
            LevelManager.Levels.Clear();
            SelectableLevel throwing = Register("LLL Throws", new ThrowingExtendedLevel());

            Assert(!Hidden(throwing), row + " A throwing LLL flag leaves the route listed");
            Assert(!Hidden(throwing), row + " A repeated throwing read still leaves the route listed");
            Equal(1, TerminalBootstrap.Log.Infos.Count(info => info.Contains("route visibility unreadable", StringComparison.Ordinal)),
                row + " The throwing flag is logged once across both calls");

            SelectableLevel plain = Register("LLL After Throw", new ExtendedLevel { IsRouteHidden = true });
            Assert(Hidden(plain), row + " A later ordinary ExtendedLevel still hides its route");
            LevelManager.Levels[plain].IsRouteHidden = false;
            Assert(!Hidden(plain), row + " The binding still reads changes after the throwing getter");
        }

        // #1760 W14-A: LLL flags the Company moon hidden because vanilla's moons text never says
        // "Gordion", though vanilla routes there. A level the special rule claims is not dropped
        // when IsRouteHidden is the only hider.
        private static void SpecialRouteLllHiddenIsKept()
        {
            const string row = "[1760-W14A-R9 SpecialRouteLllHiddenIsKept]";
            LevelManager.Levels.Clear();
            ResetSpecialMoonRule();
            SelectableLevel gordion = Register("71 Gordion", new ExtendedLevel { IsRouteHidden = true }, spawns: false);
            SelectableLevel noInterior = Register("Barren", new ExtendedLevel { IsRouteHidden = true }, flows: new[] { new IntWithRarity { id = 0, rarity = 0 } });
            SelectableLevel openSpecial = Register("Open Special", new ExtendedLevel(), spawns: false);

            Equal(RouteHiders.LevelLoaderHidden, MoonRouteVisibility.GetHiders(gordion),
                row + " The owner's answer is unchanged: LLL still reports the Company moon hidden");
            Assert(!MoonRouteVisibility.IsDropped(gordion, "company", out RouteHiders hiders) && hiders == RouteHiders.LevelLoaderHidden,
                row + " A non-spawning level LLL hides stays listed, and the answer still names the owner");
            Assert(!MoonRouteVisibility.IsDropped(noInterior, "barren", out hiders) && hiders == RouteHiders.LevelLoaderHidden,
                row + " A level whose interior cannot be rolled is special too, so it stays listed");
            Assert(!MoonRouteVisibility.IsDropped(openSpecial, "open", out hiders) && hiders == RouteHiders.None,
                row + " A special level no owner hides stays listed and reports no owner");
            Assert(!MoonRouteVisibility.IsDropped(null, "none", out hiders) && hiders == RouteHiders.None,
                row + " A null level is never dropped");
        }

        // #1760 W14-A: the live End moon is non-spawning and hidden by LLL IsRouteHidden AND DawnLib's
        // predicate. DawnLib's answer and LLL's removal are live owner decisions, so they still drop it.
        private static void SpecialRouteDawnHiddenOrRemovedIsDropped()
        {
            const string row = "[1760-W14A-R13 SpecialRouteDawnHiddenOrRemovedIsDropped]";
            LevelManager.Levels.Clear();
            ResetSpecialMoonRule();
            SelectableLevel dawnOnly = DawnLevel("Dawn Only", new ConstantTerminalPredicate(new TerminalPurchaseResult.HiddenPurchaseResult()));
            dawnOnly.spawnEnemiesAndScrap = false;
            SelectableLevel end = DawnLevel("End", new ConstantTerminalPredicate(new TerminalPurchaseResult.HiddenPurchaseResult()));
            end.spawnEnemiesAndScrap = false;
            LevelManager.Levels[end] = new ExtendedLevel { IsRouteHidden = true };
            SelectableLevel removed = Register("Removed Special", new ExtendedLevel { IsRouteRemoved = true, ContentType = ContentType.Custom }, spawns: false);

            Assert(SpecialMoonRule.IsSpecial(dawnOnly, "dawn") && SpecialMoonRule.IsSpecial(end, "end") && SpecialMoonRule.IsSpecial(removed, "removed"),
                row + " Precondition: every level here is special, so only the owners' answer can drop it");
            Assert(MoonRouteVisibility.IsDropped(dawnOnly, "dawn", out RouteHiders hiders) && hiders == RouteHiders.DawnHidden,
                row + " A special level only DawnLib's predicate hides is dropped");
            Assert(MoonRouteVisibility.IsDropped(end, "end", out hiders) && hiders == (RouteHiders.LevelLoaderHidden | RouteHiders.DawnHidden),
                row + " A special level both LLL IsRouteHidden and DawnLib hide is dropped, naming both owners");
            Assert(MoonRouteVisibility.IsDropped(removed, "removed", out hiders) && hiders == RouteHiders.LevelLoaderRemoved,
                row + " A special level LLL removes (non-External content) is dropped");
        }

        private static void HiddenNormalRouteIsDropped()
        {
            const string row = "[1760-W14A-R10 HiddenNormalRouteIsDropped]";
            LevelManager.Levels.Clear();
            ResetSpecialMoonRule();
            SelectableLevel rollable = Register("Rollable", new ExtendedLevel { IsRouteHidden = true },
                flows: new[] { new IntWithRarity { id = 0, rarity = 100 } });
            SelectableLevel emptyFlows = Register("Empty Flows", new ExtendedLevel { IsRouteHidden = true }, flows: Array.Empty<IntWithRarity>());
            SelectableLevel visible = Register("Visible", new ExtendedLevel(), flows: Array.Empty<IntWithRarity>());

            Assert(MoonRouteVisibility.IsDropped(rollable, "rollable", out RouteHiders hiders) && hiders == RouteHiders.LevelLoaderHidden,
                row + " A hidden level that spawns scrap with a rollable interior is dropped");
            Assert(MoonRouteVisibility.IsDropped(emptyFlows, "empty", out hiders) && hiders == RouteHiders.LevelLoaderHidden,
                row + " An empty flow list is not special (vanilla generates its default flow), so a hidden level is dropped");
            Assert(!MoonRouteVisibility.IsDropped(visible, "visible", out hiders) && hiders == RouteHiders.None,
                row + " A level no owner hides is listed");
        }

        private static void HidersNameEveryOwnerThatFired()
        {
            const string row = "[1760-W14A-R11 HidersNameEveryOwnerThatFired]";
            LevelManager.Levels.Clear();
            SelectableLevel removed = Register("Removed Custom", new ExtendedLevel { IsRouteRemoved = true, ContentType = ContentType.Custom });
            SelectableLevel external = Register("Removed External", new ExtendedLevel { IsRouteRemoved = true, ContentType = ContentType.External });
            SelectableLevel dawn = DawnLevel("Dawn Hidden", new ConstantTerminalPredicate(new TerminalPurchaseResult.HiddenPurchaseResult()));
            SelectableLevel both = DawnLevel("Both Hide", new ConstantTerminalPredicate(new TerminalPurchaseResult.HiddenPurchaseResult()));
            LevelManager.Levels[both] = new ExtendedLevel { IsRouteHidden = true };
            SelectableLevel everything = DawnLevel("Everything", new ConstantTerminalPredicate(new TerminalPurchaseResult.HiddenPurchaseResult()));
            LevelManager.Levels[everything] = new ExtendedLevel { IsRouteHidden = true, IsRouteRemoved = true, ContentType = ContentType.Vanilla };

            Equal(RouteHiders.LevelLoaderRemoved, MoonRouteVisibility.GetHiders(removed), row + " Removed non-External content is LevelLoaderRemoved");
            Equal(RouteHiders.None, MoonRouteVisibility.GetHiders(external), row + " Removed External content is DawnLib's hand-over, not a hider");
            Equal(RouteHiders.DawnHidden, MoonRouteVisibility.GetHiders(dawn), row + " A HiddenPurchaseResult is DawnHidden");
            Equal(RouteHiders.LevelLoaderHidden | RouteHiders.DawnHidden, MoonRouteVisibility.GetHiders(both),
                row + " Both owners are consulted, so a route both hide names both");
            Equal(RouteHiders.LevelLoaderHidden | RouteHiders.LevelLoaderRemoved | RouteHiders.DawnHidden, MoonRouteVisibility.GetHiders(everything),
                row + " Both LLL flags and Dawn are reported together");
            Equal("LethalLevelLoader IsRouteHidden and DawnLib HiddenPurchaseResult",
                MoonRouteVisibility.DescribeHiders(RouteHiders.LevelLoaderHidden | RouteHiders.DawnHidden),
                row + " The log names the owners in a fixed order joined with ' and '");
            Equal("LethalLevelLoader IsRouteRemoved", MoonRouteVisibility.DescribeHiders(RouteHiders.LevelLoaderRemoved),
                row + " LLL removal is named apart from LLL hiding");
        }

        private static void ResetSpecialMoonRule()
        {
            SpecialMoonRule.Configure(null);
            SpecialMoonRule.SetDropOffDeskProbeForTests(null);
            StartOfRound.Instance = null;
        }

        private static bool Hidden(SelectableLevel level) => MoonRouteVisibility.GetHiders(level) != RouteHiders.None;

        private static SelectableLevel Register(string name, ExtendedLevel extended, bool spawns = true, IntWithRarity[] flows = null)
        {
            var level = new SelectableLevel { PlanetName = name, spawnEnemiesAndScrap = spawns, dungeonFlowTypes = flows };
            LevelManager.Levels[level] = extended;
            return level;
        }

        private static SelectableLevel DawnLevel(string name, ITerminalPurchasePredicate predicate)
        {
            return new SelectableLevel
            {
                PlanetName = name,
                DawnInfo = new DawnMoonInfo { DawnPurchaseInfo = new DawnPurchaseInfo { PurchasePredicate = predicate } },
            };
        }

        private sealed class ThrowingExtendedLevel : ExtendedLevel
        {
            public override bool IsRouteHidden => throw new InvalidOperationException("route hidden flag failed");
        }

        private sealed class ThrowingPredicate : ITerminalPurchasePredicate
        {
            public TerminalPurchaseResult CanPurchase() => throw new InvalidOperationException("predicate failed");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{message}: expected [{expected}] got [{actual}]");
        }
    }
}
