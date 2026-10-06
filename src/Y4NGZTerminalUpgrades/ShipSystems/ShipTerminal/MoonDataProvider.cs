using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCore.Modules.Objectives;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class MoonDataProvider
    {
        /// <summary>
        /// #683: the fuel-side grouping key for "every moon, because this profile has no
        /// constellations". It is a key, never a display name -- nothing renders it, and
        /// <see cref="ConstellationInfo.Name"/> stays blank so it cannot leak onto a screen.
        /// It matches the key Ship Systems' own server-side route request falls back to, so
        /// the custom terminal and the vanilla terminal bucket routes the same way.
        /// </summary>
        internal const string UngroupedFuelGroupKey = "frontier";

        private static bool _contractApiResolved;
        private static MethodInfo _contractRefreshMethod;
        private static MethodInfo _contractNameForLevelMethod;
        private static MethodInfo _contractNameForLevelIdMethod;
        private static MethodInfo _contractShortNameForLevelMethod;
        private static MethodInfo _contractShortNameForLevelIdMethod;
        private static MethodInfo _contractGameplayForLevelMethod;
        private static MethodInfo _contractGameplayForLevelIdMethod;
        private static MethodInfo _contractTitleForLevelMethod;
        private static MethodInfo _contractTitleForLevelIdMethod;
        private static MethodInfo _contractBriefingForLevelMethod;
        private static MethodInfo _contractBriefingForLevelIdMethod;
        private static MethodInfo _contractArtForLevelMethod;
        private static MethodInfo _contractArtForLevelIdMethod;
        private static MethodInfo _contractLockForLevelMethod;
        private static MethodInfo _contractLockForLevelIdMethod;

        internal static List<MoonRouteInfo> DiscoverRoutes(Terminal terminal)
        {
            var routes = new List<MoonRouteInfo>();
            var start = StartOfRound.Instance;
            var levels = start?.levels;
            TerminalKeyword routeKeyword = null;

            if (terminal?.terminalNodes?.allKeywords != null)
            {
                routeKeyword = terminal.terminalNodes.allKeywords
                    .FirstOrDefault(k => k != null
                        && k.isVerb
                        && string.Equals(k.word, "route", StringComparison.OrdinalIgnoreCase));

                if (routeKeyword?.compatibleNouns != null)
                {
                    int sort = 0;
                    foreach (CompatibleNoun compat in routeKeyword.compatibleNouns)
                    {
                        TerminalNode node = compat?.result;
                        if (node == null)
                            continue;

                        // #658: LethalLevelLoader-managed catalogues leave the preview node's
                        // buyRerouteToMoon unset; only the confirm child carries the id. Vanilla
                        // sets it on both, so prefer the preview and fall back to the children.
                        int rerouteIndex = node.buyRerouteToMoon;
                        if (rerouteIndex < 0 && node.terminalOptions != null)
                        {
                            rerouteIndex = node.terminalOptions
                                .Select(option => option?.result)
                                .Where(result => result != null && result.buyRerouteToMoon >= 0)
                                .Select(result => result.buyRerouteToMoon)
                                .DefaultIfEmpty(-1)
                                .First();
                        }
                        if (rerouteIndex < 0)
                            continue;

                        SelectableLevel level = ResolveLevel(levels, rerouteIndex);
                        if (level == null)
                            continue;

                        routes.Add(new MoonRouteInfo
                        {
                            Level = level,
                            Node = node,
                            NounKeyword = compat.noun,
                            RouteIndex = rerouteIndex,
                            Price = ResolveRoutePrice(node, rerouteIndex),
                            SortIndex = sort++,
                        });
                    }
                }
            }

            if (routes.Count == 0 && levels != null)
            {
                // #658: every route built here has no purchase node, so selection can only
                // answer "Route node unavailable" — say why the keyword scan came up empty.
                int nounCount = routeKeyword?.compatibleNouns?.Length ?? 0;
                int rerouteNounCount = routeKeyword?.compatibleNouns?.Count(c => c?.result != null && c.result.buyRerouteToMoon >= 0) ?? 0;
                TerminalBootstrap.Log?.LogWarning(
                    $"[Moons] Route discovery found no usable route nodes (routeKeyword={(routeKeyword == null ? "missing" : "present")}, nouns={nounCount}, nounsWithReroute={rerouteNounCount}, levels={levels.Length}); falling back to a node-less level list. Moons will render but cannot route.");
                for (int i = 0; i < levels.Length; i++)
                {
                    if (levels[i] == null)
                        continue;

                    routes.Add(new MoonRouteInfo
                    {
                        Level = levels[i],
                        RouteIndex = i,
                        Price = 0,
                        SortIndex = i,
                    });
                }
            }

            return routes
                .GroupBy(r => r.RouteIndex)
                .Select(g => g.First())
                .OrderBy(r => r.SortIndex)
                .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Vanilla charges the route on the confirm node, not on the preview node the
        /// "route" verb points at, so the confirm child is checked first.
        /// </summary>
        private static int ResolveRoutePrice(TerminalNode node, int rerouteIndex)
        {
            if (node == null)
                return 0;

            if (node.terminalOptions != null)
            {
                foreach (CompatibleNoun option in node.terminalOptions)
                {
                    TerminalNode confirm = option?.result;
                    if (confirm != null && confirm.buyRerouteToMoon == rerouteIndex && confirm.itemCost > 0)
                        return confirm.itemCost;
                }
            }

            return Mathf.Max(0, node.itemCost);
        }

        private static TerminalNode ResolveRoutePurchaseNode(MoonRouteInfo route)
        {
            TerminalNode previewNode = route?.Node;
            if (previewNode == null)
                return null;

            if (previewNode.terminalOptions != null)
            {
                TerminalNode purchaseNode = previewNode.terminalOptions
                    .Where(option => option?.result != null
                        && option.result.buyRerouteToMoon == route.RouteIndex)
                    .OrderByDescending(option => string.Equals(
                        option.noun?.word,
                        "confirm",
                        StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(option => option.result.itemCost > 0)
                    .Select(option => option.result)
                    .FirstOrDefault();

                if (purchaseNode != null)
                    return purchaseNode;
            }

            return previewNode.buyRerouteToMoon == route.RouteIndex ? previewNode : null;
        }

        internal static List<ConstellationInfo> BuildConstellations(Terminal terminal)
        {
            List<MoonRouteInfo> routes = DiscoverRoutes(terminal);
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            // #613 task 2.1: this block used to call Monitor Takeover's FinaleRoutePolicy
            // directly. It now asks Y4NGZCore, because Ship Systems must build this catalogue on
            // a profile where Monitor Takeover is not installed — see FinaleRoutes, where the
            // absent answer is "nothing hidden, nothing blocked".
            //
            // Branch parity with the pre-split shape, which was `if (IsFinaleActive)` /
            // `else FilterCatalogue(...)`: TryGetForcedRoute is false both when the finale is
            // inactive AND when it is active but its target moon is missing. The second case used
            // to fall out of the `if` with `routes` unfiltered; it now reaches the `else` and runs
            // IsRouteVisibleInCatalogue, which for "finale active, target missing" is the same
            // fail-open the old FilterCatalogue returned (`target < 0 ? source : ...`). Same
            // routes, same order, one fewer way to express it.
            Y4NGZCore.Modules.Routes.FinaleRoutes.EnsureCatalogueFilterInstalled();
            if (Y4NGZCore.Modules.Routes.FinaleRoutes.TryGetForcedRoute(out int targetIndex, out string endgameConstellationName))
            {
                MoonRouteInfo targetRoute = routes.FirstOrDefault(route => route.RouteIndex == targetIndex);
                SelectableLevel[] levels = StartOfRound.Instance?.levels;
                if (targetRoute == null && levels != null
                    && targetIndex < levels.Length && levels[targetIndex] != null)
                {
                    targetRoute = new MoonRouteInfo
                    {
                        Level = levels[targetIndex],
                        RouteIndex = targetIndex,
                        Price = 0,
                        SortIndex = 0,
                    };
                }

                if (targetRoute != null)
                {
                    var endgame = new ConstellationInfo
                    {
                        Name = endgameConstellationName,
                        MoonNames = new List<string> { targetRoute.DisplayName },
                        Routes = new List<MoonRouteInfo> { targetRoute },
                        Unlocked = true,
                    };
                    ShipFuelAdapter.NoteConstellationRoutes(endgame);
                    return new List<ConstellationInfo> { endgame };
                }
            }
            else
            {
                routes = routes
                    .Where(route => Y4NGZCore.Modules.Routes.FinaleRoutes.IsRouteVisibleInCatalogue(route.RouteIndex, route.Level))
                    .ToList();
            }
#endif
            // #862: a moon locked behind a quota milestone is not drawn at all, the way a
            // locked constellation is not. Filtered here rather than in RebuildMoonRows because
            // a route the host will refuse must not reach the fuel quote or the route table
            // either; the constellation itself stays, so its other moons remain reachable.
            routes = routes
                .Where(route => QuotaMoonRouteGate.IsUnlocked(route.Level?.PlanetName ?? route.DisplayName))
                .ToList();

            Dictionary<string, List<string>> map = ConstellationMoonMap.Load();
            var result = new List<ConstellationInfo>();

            foreach (var pair in map)
            {
                string displayName = GetDisplayName(pair.Key, pair.Value);
                var info = new ConstellationInfo
                {
                    Name = displayName,
                    MoonNames = pair.Value.ToList(),
                    Unlocked = ConstellationUnlockRules.IsUnlocked(displayName),
                };

                var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < info.MoonNames.Count; i++)
                {
                    string key = TerminalText.NormalizeKey(info.MoonNames[i]);
                    if (!order.ContainsKey(key))
                        order.Add(key, i);
                }

                info.Routes = routes
                    .Where(route => MoonMatches(route, pair.Value))
                    .OrderBy(route => GetOrder(route, order))
                    .ThenBy(route => route.SortIndex)
                    .ThenBy(route => route.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
                // #613 task 2.1: the same three questions, asked of Y4NGZCore. IsHiddenMoonName
                // replaces IsStadiumIdentity and IsHiddenConstellationName replaces
                // IsEndgameConstellation — the policy's own wording for what it is hiding, rather
                // than the name of the one thing it happens to hide today. Both read false with no
                // policy installed, which leaves an empty constellation visible instead of
                // silently dropping one this profile has no owner for.
                if (!Y4NGZCore.Modules.Routes.FinaleRoutes.IsFinaleActive
                    && info.Routes.Count == 0
                    && (Y4NGZCore.Modules.Routes.FinaleRoutes.IsHiddenConstellationName(displayName)
                        || pair.Value.Any(Y4NGZCore.Modules.Routes.FinaleRoutes.IsHiddenMoonName)))
                {
                    continue;
                }
#endif

                ShipFuelAdapter.NoteConstellationRoutes(info);
                result.Add(info);
            }

            // An empty catch-all would be a navigation dead end: the standalone layout
            // pins focus to a rail that has nothing selectable on it. With no routes
            // at all, leave the list empty and let the "No route data" state show.
            //
            // #683: this group carries a key and no name. The key is the data model -- it
            // buckets every moon into one fuel group so crossing between them is not billed
            // as a constellation entry each time, which is what a profile with no
            // constellations mod should feel like. The name is presentation, and there is no
            // constellation to name here: the old hardcoded "Frontier" was printed verbatim
            // on the vanilla planet-info and route-confirm screens, naming a constellation
            // the player's profile did not have.
            if (result.Count == 0 && routes != null && routes.Count > 0)
            {
                var fallback = new ConstellationInfo
                {
                    Name = string.Empty,
                    GroupKey = UngroupedFuelGroupKey,
                    MoonNames = routes.Select(r => r.DisplayName).ToList(),
                    Routes = routes,
                    Unlocked = true,
                    IsFallback = true,
                };
                ShipFuelAdapter.NoteConstellationRoutes(fallback);
                result.Add(fallback);
            }

            return result;
        }

        internal static RouteResult AttemptRoute(Terminal terminal, MoonRouteInfo route)
        {
            StartOfRound start = StartOfRound.Instance;
            if (terminal == null)
                return RouteResult.NoTerminal;
            if (start == null || route == null || route.Level == null || route.RouteIndex < 0)
            {
                TerminalBootstrap.Log?.LogWarning(
                    $"[Moons] Route attempt rejected before node resolution: start={(start == null ? "null" : "ok")}, route={(route == null ? "null" : route.DisplayName)}, level={(route?.Level == null ? "null" : "ok")}, routeIndex={route?.RouteIndex ?? -1}.");
                return RouteResult.NoRoute;
            }
            if (start.isChallengeFile)
                return RouteResult.ChallengeFile;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            if (Y4NGZCore.Modules.Routes.FinaleRoutes.ShouldBlockRouteAttempt(route.RouteIndex))
                return RouteResult.RouteLocked;
#endif
            ClearStaleDungeonGenerationFlagForOrbit(start);
            if (!start.inShipPhase || start.travellingToNewLevel || start.beganLoadingNewLevel
                || (RoundManager.Instance != null && RoundManager.Instance.dungeonIsGenerating))
                return RouteResult.ShipBusy;
            if (terminal.useCreditsCooldown)
                return RouteResult.CreditsBusy;
            if (IsCurrentRoute(route))
                return RouteResult.AlreadyOrbiting;

            ConstellationInfo constellation = FindConstellationForRoute(terminal, route);
            TerminalFuelQuote fuelQuote = ShipFuelAdapter.GetQuote(route, constellation);
            if (!fuelQuote.IsAffordable)
            {
                ShipFuelAdapter.RememberQuote(route, fuelQuote);
                return RouteResult.NotEnoughFuel;
            }

            TerminalNode purchaseNode = ResolveRoutePurchaseNode(route);
            if (purchaseNode == null)
            {
                TerminalNode preview = route.Node;
                string optionSummary = preview?.terminalOptions == null
                    ? "none"
                    : string.Join(", ", preview.terminalOptions.Select(o =>
                        $"{o?.noun?.word ?? "?"}->reroute={(o?.result == null ? "null" : o.result.buyRerouteToMoon.ToString())}"));
                TerminalBootstrap.Log?.LogWarning(
                    $"[Moons] No purchase node for {route.DisplayName}: previewNode={(preview == null ? "null (node-less fallback route)" : preview.name)}, previewReroute={preview?.buyRerouteToMoon ?? -99}, expectedRouteIndex={route.RouteIndex}, options=[{optionSummary}].");
                return RouteResult.NoRoute;
            }

            try
            {
                // Use vanilla's purchase seam so LMU, DawnLib, TerminalStuff, fuel,
                // progression, and unknown compatibility patches can approve or deny
                // the same node they observe when a player types ROUTE ... CONFIRM.
                terminal.LoadNewNodeIfAffordable(purchaseNode);
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Moons] Standard route purchase failed for {route.DisplayName}: {e.Message}");
                return RouteResult.RouteRejected;
            }

            if (!terminal.useCreditsCooldown && !start.travellingToNewLevel && !IsCurrentRoute(route))
            {
                int evaluatedCost = Mathf.Max(0, purchaseNode.itemCost);
                if (evaluatedCost > terminal.groupCredits)
                {
                    route.Price = evaluatedCost;
                    return RouteResult.NotEnoughCredits;
                }
                return RouteResult.RouteRejected;
            }

            return start.IsServer ? RouteResult.Success : RouteResult.RequestSent;
        }

        private static void ClearStaleDungeonGenerationFlagForOrbit(StartOfRound start)
        {
            RoundManager round = RoundManager.Instance;
            if (start == null || round == null || !round.dungeonIsGenerating)
                return;

            if (start.inShipPhase && !start.travellingToNewLevel && !start.beganLoadingNewLevel)
                round.dungeonIsGenerating = false;
        }

        internal static string RouteResultToText(RouteResult result, MoonRouteInfo route)
        {
            switch (result)
            {
                case RouteResult.Success:
                    return $"Autopilot routing to {route.DisplayName}.";
                case RouteResult.RequestSent:
                    return $"Route request sent for {route.DisplayName}. Awaiting ship fuel authorization.";
                case RouteResult.AlreadyOrbiting:
                    return "The ship is already in orbit around this moon.";
                case RouteResult.ChallengeFile:
                    return "Routing is disabled during challenge moons.";
                case RouteResult.RouteLocked:
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
                {
                    // #613 task 2.1: an absent finale policy answers with an empty string, which
                    // must never reach the screen — fall through to the same generic line the
                    // non-CUSTOMPASS build below has always used.
                    string denial = Y4NGZCore.Modules.Routes.FinaleRoutes.GetRouteDenialText(
                        route?.RouteIndex ?? -1);
                    return string.IsNullOrEmpty(denial)
                        ? "That route is currently unavailable."
                        : denial;
                }
#else
                    return "That route is currently unavailable.";
#endif
                case RouteResult.ShipBusy:
                    return "The ship cannot change route right now.";
                case RouteResult.CreditsBusy:
                    return "The terminal is still syncing route authorization.";
                case RouteResult.NoTerminal:
                    return "Terminal unavailable.";
                case RouteResult.NotEnoughCredits:
                    return $"Insufficient credits. Routing to {route?.DisplayName ?? "that moon"} costs ${route?.Price ?? 0}.";
                case RouteResult.NotEnoughFuel:
                    TerminalFuelQuote quote = ShipFuelAdapter.GetLastQuote(route);
                    return string.IsNullOrWhiteSpace(quote.DenialText)
                        ? "Insufficient ship fuel for that route."
                        : quote.DenialText;
                case RouteResult.RouteRejected:
                    return "That route was declined by a terminal or progression rule.";
                default:
                    return "Route node unavailable.";
            }
        }

        internal static bool IsCurrentRoute(MoonRouteInfo route)
        {
            StartOfRound start = StartOfRound.Instance;
            if (start == null || route == null)
                return false;

            return start.currentLevelID == route.RouteIndex
                || (start.currentLevel != null && route.Level != null && start.currentLevel == route.Level);
        }

        internal static string FormatWeather(SelectableLevel level)
        {
            if (IsCompanyMoon(level))
                return "Safe";
            if (level == null)
                return "Unknown";

            return level.currentWeather == LevelWeatherType.None
                ? "Clear"
                : level.currentWeather.ToString();
        }

        internal static string FormatWeatherColored(SelectableLevel level)
        {
            string weather = FormatWeather(level);
            return IsFlaggedWeather(weather) ? TerminalPalette.WarningText(weather) : weather;
        }

        internal static string FormatRisk(SelectableLevel level)
        {
            if (IsCompanyMoon(level))
                return "Safe";

            string risk = level?.riskLevel;
            return string.IsNullOrWhiteSpace(risk) ? "Unknown" : risk.Trim();
        }

        internal static void RefreshContractAssignments()
        {
            // Unconditional: a documented no-op with no assignment owner registered.
            MoonAssignments.RefreshAssignments("lgu terminal moons");

            ResolveContractApi();
            try
            {
                _contractRefreshMethod?.Invoke(null, new object[] { "lgu terminal moons" });
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Moons] Contract assignment refresh failed: {e.Message}");
            }
        }

        internal static void LockContractForRoute(MoonRouteInfo route, string reason)
        {
            ResolveContractApi();
            if (route == null)
                return;

            // Lock through the resolved level first for the same reason the labels do:
            // the levelId path cannot lock a different moon than the row displayed when
            // a moon pack's route index disagrees with StartOfRound.levels ordering.
            bool locked = false;
            if (route.Level != null)
                locked = MoonAssignments.LockByLevelId(route.Level.levelID, reason);
            if (!locked && route.RouteIndex >= 0)
                locked = MoonAssignments.LockByLevelIndex(route.RouteIndex, reason);
            if (locked)
                return;

            if (_contractLockForLevelIdMethod != null && route.Level != null)
            {
                try
                {
                    locked = _contractLockForLevelIdMethod.Invoke(null, new object[] { route.Level.levelID, reason }) is bool result && result;
                }
                catch (Exception e)
                {
                    TerminalBootstrap.Log?.LogWarning($"[Moons] Contract level-id lock failed for {route.DisplayName}: {e.Message}");
                }
            }

            if (locked || _contractLockForLevelMethod == null || route.RouteIndex < 0)
                return;

            try
            {
                _contractLockForLevelMethod.Invoke(null, new object[] { route.RouteIndex, reason });
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Moons] Contract route-index lock failed for {route.DisplayName}: {e.Message}");
            }
        }

        internal static string GetContractLabel(SelectableLevel level)
        {
            if (TryAssignmentField(level, -1, a => a.DisplayName, out string assigned))
                return assigned;

            ResolveContractApi();
            if (level == null || _contractNameForLevelIdMethod == null)
                return "None";

            try
            {
                string value = _contractNameForLevelIdMethod.Invoke(null, new object[] { level.levelID }) as string;
                return string.IsNullOrWhiteSpace(value) ? "None" : value;
            }
            catch
            {
                return "None";
            }
        }

        internal static string GetContractLabel(MoonRouteInfo route)
        {
            if (TryAssignmentField(route, a => a.DisplayName, out string assigned))
                return assigned;

            ResolveContractApi();
            return InvokeContractString(
                _contractNameForLevelMethod,
                route?.RouteIndex ?? -1,
                _contractNameForLevelIdMethod,
                route?.Level,
                "None");
        }

        /// <summary>
        /// Short contract label for the fixed-width table cell. Falls back to the
        /// display name when the loaded contract assembly predates ShortName.
        /// </summary>
        internal static string GetContractShortName(MoonRouteInfo route)
        {
            if (TryAssignmentField(route, a => a.ShortName, out string assigned))
                return assigned;

            ResolveContractApi();
            if (_contractShortNameForLevelIdMethod == null && _contractShortNameForLevelMethod == null)
                return CompactContractLabel(GetContractLabel(route));

            return InvokeContractString(
                _contractShortNameForLevelMethod,
                route?.RouteIndex ?? -1,
                _contractShortNameForLevelIdMethod,
                route?.Level,
                "None");
        }

        internal static string GetContractGameplayDescription(MoonRouteInfo route)
        {
            if (TryAssignmentField(route, a => a.GameplayDescription, out string assigned))
                return assigned;

            ResolveContractApi();
            if (_contractGameplayForLevelIdMethod == null && _contractGameplayForLevelMethod == null)
                return GetContractBriefing(route);

            return InvokeContractString(
                _contractGameplayForLevelMethod,
                route?.RouteIndex ?? -1,
                _contractGameplayForLevelIdMethod,
                route?.Level,
                GetContractBriefing(route));
        }

        /// <summary>Last-resort shortening for contract assemblies without ShortName.</summary>
        private static string CompactContractLabel(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "None";

            switch (value.Trim().ToLowerInvariant())
            {
                case "blackout audit":
                    return "Blackout";
                case "containment breach":
                    return "Breach";
                case "shadow raid":
                    return "Raid";
                case "whistleblower":
                    return "Whistle";
                case "waste disposal":
                    return "Disposal";
                case "pest control":
                    return "Pest";
                case "payload haul":
                    return "Payload";
                default:
                    return value.Trim();
            }
        }

        internal static string GetContractTitle(SelectableLevel level)
        {
            if (TryAssignmentField(level, -1, a => a.Title, out string assigned))
                return assigned;

            ResolveContractApi();
            return InvokeContractString(_contractTitleForLevelIdMethod, level, "NO CONTRACT");
        }

        internal static string GetContractTitle(MoonRouteInfo route)
        {
            if (TryAssignmentField(route, a => a.Title, out string assigned))
                return assigned;

            ResolveContractApi();
            return InvokeContractString(
                _contractTitleForLevelMethod,
                route?.RouteIndex ?? -1,
                _contractTitleForLevelIdMethod,
                route?.Level,
                "NO CONTRACT");
        }

        internal static string GetContractBriefing(SelectableLevel level)
        {
            if (TryAssignmentField(level, -1, a => a.Briefing, out string assigned))
                return assigned;

            ResolveContractApi();
            return InvokeContractString(
                _contractBriefingForLevelIdMethod,
                level,
                "No additional Company directive is attached to this moon.");
        }

        internal static string GetContractBriefing(MoonRouteInfo route)
        {
            if (TryAssignmentField(route, a => a.Briefing, out string assigned))
                return assigned;

            ResolveContractApi();
            return InvokeContractString(
                _contractBriefingForLevelMethod,
                route?.RouteIndex ?? -1,
                _contractBriefingForLevelIdMethod,
                route?.Level,
                "No additional Company directive is attached to this moon.");
        }

        internal static string GetContractArt(SelectableLevel level)
        {
            if (TryAssignmentField(level, -1, a => a.ArtKey, out string assigned))
                return assigned;

            ResolveContractApi();
            return InvokeContractString(_contractArtForLevelIdMethod, level, string.Empty);
        }

        internal static string GetContractArt(MoonRouteInfo route)
        {
            if (TryAssignmentField(route, a => a.ArtKey, out string assigned))
                return assigned;

            ResolveContractApi();
            return InvokeContractString(
                _contractArtForLevelMethod,
                route?.RouteIndex ?? -1,
                _contractArtForLevelIdMethod,
                route?.Level,
                string.Empty);
        }

        internal static bool IsCompanyMoon(SelectableLevel level)
        {
            return IsCompanyMoonName(level?.PlanetName);
        }

        internal static bool IsCompanyMoonName(string name)
        {
            name = name ?? string.Empty;
            return name.IndexOf("Gordion", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Company", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>True when the constellation holds the Company moon, by discovered route or by configured moon name.</summary>
        internal static bool IsCompanyConstellation(ConstellationInfo constellation)
        {
            if (constellation == null)
                return false;

            if (constellation.Routes != null && constellation.Routes.Any(route => IsCompanyMoon(route?.Level)))
                return true;

            return constellation.MoonNames != null && constellation.MoonNames.Any(IsCompanyMoonName);
        }

        private static SelectableLevel ResolveLevel(SelectableLevel[] levels, int routeIndex)
        {
            if (levels == null)
                return null;
            if (routeIndex >= 0 && routeIndex < levels.Length)
                return levels[routeIndex];
            return levels.FirstOrDefault(level => level != null && level.levelID == routeIndex);
        }

        private static bool MoonMatches(MoonRouteInfo route, List<string> moonNames)
        {
            if (route?.Level == null || moonNames == null)
                return false;

            string display = TerminalText.NormalizeKey(route.DisplayName);
            string planet = TerminalText.NormalizeKey(route.Level.PlanetName);
            string noun = TerminalText.NormalizeKey(route.NounKeyword?.word);

            foreach (string rawMoon in moonNames)
            {
                string moon = TerminalText.NormalizeKey(rawMoon);
                if (string.IsNullOrWhiteSpace(moon))
                    continue;

                if (display.Contains(moon)
                    || planet.Contains(moon)
                    || (!string.IsNullOrWhiteSpace(noun) && (noun.Contains(moon) || moon.Contains(noun))))
                    return true;
            }

            return false;
        }

        private static int GetOrder(MoonRouteInfo route, Dictionary<string, int> order)
        {
            if (route?.Level == null || order == null || order.Count == 0)
                return 9999;

            string display = TerminalText.NormalizeKey(route.DisplayName);
            string planet = TerminalText.NormalizeKey(route.Level.PlanetName);
            string noun = TerminalText.NormalizeKey(route.NounKeyword?.word);

            foreach (var pair in order)
            {
                if (display.Contains(pair.Key)
                    || planet.Contains(pair.Key)
                    || (!string.IsNullOrWhiteSpace(noun) && (noun.Contains(pair.Key) || pair.Key.Contains(noun))))
                    return pair.Value;
            }

            return 9999;
        }

        private static ConstellationInfo FindConstellationForRoute(Terminal terminal, MoonRouteInfo route)
        {
            if (route == null)
                return null;

            return BuildConstellations(terminal)
                .FirstOrDefault(constellation => constellation.Routes.Any(candidate => candidate.RouteIndex == route.RouteIndex));
        }

        private static string GetDisplayName(string normalizedKey, List<string> moons)
        {
            string mapDisplay = ConstellationMoonMap.GetDisplayName(normalizedKey);
            if (!string.IsNullOrWhiteSpace(mapDisplay))
                return mapDisplay;

            string unlockDisplay = ConstellationUnlockRules.GetDisplayName(normalizedKey);
            if (!string.IsNullOrWhiteSpace(unlockDisplay))
                return unlockDisplay;

            return string.IsNullOrWhiteSpace(normalizedKey)
                ? "Unknown"
                : char.ToUpperInvariant(normalizedKey[0]) + normalizedKey.Substring(1);
        }

        internal static bool IsFlaggedWeather(string weather)
        {
            if (string.IsNullOrWhiteSpace(weather))
                return false;

            return weather.IndexOf("meteor", StringComparison.OrdinalIgnoreCase) >= 0
                || weather.IndexOf("tornado", StringComparison.OrdinalIgnoreCase) >= 0
                || weather.IndexOf("eclips", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ResolveContractApi()
        {
            if (_contractApiResolved)
                return;
            _contractApiResolved = true;

            try
            {
                var asm = ResolveContractAssembly();
                Type type = SafeGetContractType(asm, "LGUContractHUD.MoonContractApi");
                BindingFlags flags = BindingFlags.Public | BindingFlags.Static;

                _contractRefreshMethod = type?.GetMethod("RefreshAssignments", flags, null, new[] { typeof(string) }, null);
                _contractNameForLevelMethod = type?.GetMethod("GetDisplayNameForLevel", flags, null, new[] { typeof(int) }, null);
                _contractNameForLevelIdMethod = type?.GetMethod("GetDisplayNameForLevelId", flags, null, new[] { typeof(int) }, null);
                _contractShortNameForLevelMethod = type?.GetMethod("GetShortNameForLevel", flags, null, new[] { typeof(int) }, null);
                _contractShortNameForLevelIdMethod = type?.GetMethod("GetShortNameForLevelId", flags, null, new[] { typeof(int) }, null);
                _contractGameplayForLevelMethod = type?.GetMethod("GetGameplayDescriptionForLevel", flags, null, new[] { typeof(int) }, null);
                _contractGameplayForLevelIdMethod = type?.GetMethod("GetGameplayDescriptionForLevelId", flags, null, new[] { typeof(int) }, null);
                _contractTitleForLevelMethod = type?.GetMethod("GetTitleForLevel", flags, null, new[] { typeof(int) }, null);
                _contractTitleForLevelIdMethod = type?.GetMethod("GetTitleForLevelId", flags, null, new[] { typeof(int) }, null);
                _contractBriefingForLevelMethod = type?.GetMethod("GetBriefingForLevel", flags, null, new[] { typeof(int) }, null);
                _contractBriefingForLevelIdMethod = type?.GetMethod("GetBriefingForLevelId", flags, null, new[] { typeof(int) }, null);
                _contractArtForLevelMethod = type?.GetMethod("GetArtForLevel", flags, null, new[] { typeof(int) }, null);
                _contractArtForLevelIdMethod = type?.GetMethod("GetArtForLevelId", flags, null, new[] { typeof(int) }, null);
                _contractLockForLevelMethod = type?.GetMethod("LockContractForLevel", flags, null, new[] { typeof(int), typeof(string) }, null);
                _contractLockForLevelIdMethod = type?.GetMethod("LockContractForLevelId", flags, null, new[] { typeof(int), typeof(string) }, null);

                if (_contractNameForLevelIdMethod != null)
                    TerminalBootstrap.Log?.LogInfo($"[Moons] Contract HUD API cached from {asm.GetName().Name}.");
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Moons] Could not cache Contract HUD API: {e.Message}");
            }
        }

        /// <summary>
        /// The foreign <c>LGUContractHUD</c> mod's copy of the API, and nothing else. See
        /// <see cref="FieldSupportProvider"/> for the full note: the Y4NGZ assignment feed is a
        /// Y4NGZCore capability now, and the <c>GetName().Name == "Y4NGZCompany"</c> scan that
        /// used to find it names the monolith and would match nothing after the split — while
        /// being indistinguishable from "no contract mod is installed".
        /// </summary>
        private static Assembly ResolveContractAssembly()
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => SafeGetContractType(a, "LGUContractHUD.MoonContractApi") != null);
        }

        private static Type SafeGetContractType(Assembly assembly, string fullName)
        {
            try
            {
                return assembly?.GetType(fullName);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// One field of a moon's assignment, from the Y4NGZCore capability (#611 task 1.3).
        /// Returns false when no assignment owner is registered, the moon has no assignment, or
        /// the field is blank -- in every one of those cases the caller falls through to the
        /// LGUContractHUD reflection path and then to its own fallback text, exactly as before.
        ///
        /// <para>Level id is tried before route index, matching
        /// <see cref="InvokeContractString(MethodInfo, int, MethodInfo, SelectableLevel, string)"/>:
        /// a moon pack's route index can disagree with <c>StartOfRound.levels</c> ordering, and
        /// the id cannot label a different moon than the row being drawn.</para>
        /// </summary>
        private static bool TryAssignmentField(
            SelectableLevel level,
            int routeIndex,
            Func<MoonAssignmentPresentation, string> pick,
            out string value)
        {
            value = null;
            MoonAssignmentPresentation assignment = default;

            bool found = level != null && MoonAssignments.TryGetByLevelId(level.levelID, out assignment);
            if (!found && routeIndex >= 0)
                found = MoonAssignments.TryGetByLevelIndex(routeIndex, out assignment);
            if (!found)
                return false;

            value = pick(assignment);
            return !string.IsNullOrWhiteSpace(value);
        }

        private static bool TryAssignmentField(
            MoonRouteInfo route,
            Func<MoonAssignmentPresentation, string> pick,
            out string value) =>
            TryAssignmentField(route?.Level, route?.RouteIndex ?? -1, pick, out value);

        private static string InvokeContractString(MethodInfo method, SelectableLevel level, string fallback)
        {
            if (level == null || method == null)
                return fallback;

            try
            {
                string value = method.Invoke(null, new object[] { level.levelID }) as string;
                return string.IsNullOrWhiteSpace(value) ? fallback : value;
            }
            catch
            {
                return fallback;
            }
        }

        private static string InvokeContractString(
            MethodInfo levelIndexMethod,
            int levelIndex,
            MethodInfo levelIdMethod,
            SelectableLevel level,
            string fallback)
        {
            // Prefer the resolved level object: the levelId path re-resolves through the
            // actual SelectableLevel, so it cannot mislabel when a moon pack's route
            // index does not line up with StartOfRound.levels. The raw index path never
            // returns empty (it answers "Salvage" for any in-range index), so it must
            // only run when we could not resolve the level at all.
            if (level != null && levelIdMethod != null)
                return InvokeContractString(levelIdMethod, level, fallback);

            if (levelIndex >= 0 && levelIndexMethod != null)
            {
                try
                {
                    string value = levelIndexMethod.Invoke(null, new object[] { levelIndex }) as string;
                    if (!string.IsNullOrWhiteSpace(value))
                        return value;
                }
                catch
                {
                }
            }

            return InvokeContractString(levelIdMethod, level, fallback);
        }
    }
}
