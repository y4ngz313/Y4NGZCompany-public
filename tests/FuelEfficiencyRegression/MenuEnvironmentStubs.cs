using System;
using System.Collections.Generic;
using Y4NGZCore.Modules.Objectives;
using Y4NGZCore.Moons;

// Menu quotes use the actual MoonDataProvider. These unrelated discovery, contract,
// purchase and rendering dependencies deliberately fail if a row wanders into them.
public sealed class Terminal
{
    public static Terminal Instance;
    public bool useCreditsCooldown;
    public TerminalNode currentNode;
    public TerminalNodesList terminalNodes;
    public void LoadNewNodeIfAffordable(TerminalNode node) => throw new InvalidOperationException("Vanilla purchase is outside this fixture.");
    public string TextPostProcess(string text, TerminalNode node) => throw new InvalidOperationException("Vanilla text processing is outside this fixture.");
}
public sealed class TerminalNodesList { public TerminalKeyword[] allKeywords; }
public sealed class TerminalKeyword
{
    public bool isVerb;
    public string word;
    public CompatibleNoun[] compatibleNouns;
}
public sealed class CompatibleNoun { public TerminalKeyword noun; public TerminalNode result; }
public sealed class TerminalNode
{
    public int buyRerouteToMoon = -1, itemCost;
    public bool isConfirmationNode;
    public CompatibleNoun[] terminalOptions;
    public string displayText, name;
}

namespace Y4NGZCompany.Core
{
    // Stub for src/Y4NGZCore/Core/SpecialMoonRule.cs; only the reason type DiscoverRoutes formats is needed.
    [Flags]
    internal enum SpecialMoonReason { None = 0, NonSpawning = 1, NoInterior = 2, DropOffDesk = 4, Configured = 8 }
    internal static class SpecialMoonRule
    {
        // Stub for src/Y4NGZCore/Core/SpecialMoonRule.cs; only non-spawning classification is needed here.
        internal static bool IsSpecial(SelectableLevel level, string routeNoun) => level != null && !level.spawnEnemiesAndScrap;
        // Stub for src/Y4NGZCore/Core/SpecialMoonRule.cs; mirrors the non-spawning reason only.
        internal static SpecialMoonReason Classify(SelectableLevel level, string routeNoun) =>
            IsSpecial(level, routeNoun) ? SpecialMoonReason.NonSpawning : SpecialMoonReason.None;
        // Stub for src/Y4NGZCore/Core/SpecialMoonRule.cs; route-noun memory is outside this fixture.
        internal static void RememberRouteNoun(SelectableLevel level, string routeNoun) { }
    }
}

namespace Y4NGZCore.Modules.Objectives
{
    public sealed class MoonAssignmentPresentation { public string DisplayName = string.Empty, ShortName = string.Empty; public string Title, GameplayDescription, Briefing; public string RewardSummary = string.Empty, PenaltySummary = string.Empty; public bool NoAssignment; }
    public static class MoonAssignments
    {
        // Stub for src/Y4NGZCore/Modules/Objectives/MoonAssignmentContracts.cs; preserve the loaded-owner fallback.
        public static bool IsAvailable { get; set; } = true;
        public static void RefreshAssignments(string reason) => throw new InvalidOperationException("Contracts are outside this fixture.");
    }
}

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    // Stub for src/Y4NGZShipSystems/ShipSystems/ShipTerminal/MoonRouteVisibility.cs.
    [Flags]
    internal enum RouteHiders { None = 0, LevelLoaderHidden = 1, LevelLoaderRemoved = 2, DawnHidden = 4 }
    internal static class MoonRouteVisibility
    {
        // Stub for src/Y4NGZShipSystems/ShipSystems/ShipTerminal/MoonRouteVisibility.cs; nothing is hidden here.
        internal static bool IsDropped(SelectableLevel level, string routeNoun, out RouteHiders hiders)
        {
            hiders = RouteHiders.None;
            return false;
        }
        // Stub for src/Y4NGZShipSystems/ShipSystems/ShipTerminal/MoonRouteVisibility.cs; no hider is ever reported.
        internal static string DescribeHiders(RouteHiders hiders) => string.Empty;
    }
    // Stub for src/Y4NGZShipSystems/ShipSystems/ShipTerminal/QuotaMoonRouteGate.cs; no moon is quota-locked here.
    internal static class QuotaMoonRouteGate
    {
        internal static bool IsUnlocked(string name) => true;
    }
    // Stub for src/Y4NGZShipSystems/ShipSystems/Layout/ConstellationsModCompat.cs; no constellations mod, so one flat group.
    internal static class ConstellationsModCompat
    {
        internal static bool Installed => false;
    }
    internal static class ConstellationMoonMap
    {
        internal static List<ConstellationListing> LoadListings() => throw new InvalidOperationException("Constellation discovery is outside this fixture.");
    }
    internal static class ConstellationUnlockRules
    {
        internal static bool IsUnlocked(string name) => throw new InvalidOperationException("Constellation unlocks are outside this fixture.");
    }
    internal static class MoonContractTags
    {
        internal static string ShortTag(int levelId, int routeIndex) => throw new InvalidOperationException("Contracts are outside this fixture.");
        internal static string ShortTag(MoonAssignmentPresentation presentation) => throw new InvalidOperationException("Contracts are outside this fixture.");
        internal static bool TryGet(int levelId, int routeIndex, out MoonAssignmentPresentation presentation) =>
            throw new InvalidOperationException("Contracts are outside this fixture.");
    }
    internal static class TerminalPalette
    {
        internal static string ChromeText(string text) => throw new InvalidOperationException("Rendering is outside this fixture.");
        internal static string WhiteText(string text) => throw new InvalidOperationException("Rendering is outside this fixture.");
        internal static string GreyText(string text) => throw new InvalidOperationException("Rendering is outside this fixture.");
        internal static string AccentText(string text) => throw new InvalidOperationException("Rendering is outside this fixture.");
    }
}
