using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class MoonDataProvider
    {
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

            if (terminal?.terminalNodes?.allKeywords != null)
            {
                TerminalKeyword routeKeyword = terminal.terminalNodes.allKeywords
                    .FirstOrDefault(k => k != null
                        && k.isVerb
                        && string.Equals(k.word, "route", StringComparison.OrdinalIgnoreCase));

                if (routeKeyword?.compatibleNouns != null)
                {
                    int sort = 0;
                    foreach (CompatibleNoun compat in routeKeyword.compatibleNouns)
                    {
                        TerminalNode node = compat?.result;
                        if (node == null || node.buyRerouteToMoon < 0 || node.buyRerouteToMoon == -2)
                            continue;

                        SelectableLevel level = ResolveLevel(levels, node.buyRerouteToMoon);
                        if (level == null)
                            continue;

                        routes.Add(new MoonRouteInfo
                        {
                            Level = level,
                            Node = node,
                            NounKeyword = compat.noun,
                            RouteIndex = node.buyRerouteToMoon,
                            Price = ResolveRoutePrice(node),
                            SortIndex = sort++,
                        });
                    }
                }
            }

            if (routes.Count == 0 && levels != null)
            {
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
        private static int ResolveRoutePrice(TerminalNode node)
        {
            if (node == null)
                return 0;

            if (node.terminalOptions != null)
            {
                foreach (CompatibleNoun option in node.terminalOptions)
                {
                    TerminalNode confirm = option?.result;
                    if (confirm != null && confirm.buyRerouteToMoon == node.buyRerouteToMoon && confirm.itemCost > 0)
                        return confirm.itemCost;
                }
            }

            return Mathf.Max(0, node.itemCost);
        }

        internal static List<ConstellationInfo> BuildConstellations(Terminal terminal)
        {
            List<MoonRouteInfo> routes = DiscoverRoutes(terminal);
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.InitializeDawnFilter();
            if (Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.IsFinaleActive)
            {
                int targetIndex = Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.ResolveTargetLevelIndex();
                if (targetIndex >= 0)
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
                            Name = Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.EndgameConstellationName,
                            MoonNames = new List<string> { targetRoute.DisplayName },
                            Routes = new List<MoonRouteInfo> { targetRoute },
                            Unlocked = true,
                        };
                        ShipFuelAdapter.NoteConstellationRoutes(endgame);
                        return new List<ConstellationInfo> { endgame };
                    }
                }
            }
            else
            {
                routes = Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.FilterCatalogue(
                    routes,
                    route => route.RouteIndex,
                    route => route.Level).ToList();
            }
#endif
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
                if (!Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.IsFinaleActive
                    && info.Routes.Count == 0
                    && (Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.IsEndgameConstellation(displayName)
                        || pair.Value.Any(Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.IsStadiumIdentity)))
                {
                    continue;
                }
#endif

                ShipFuelAdapter.NoteConstellationRoutes(info);
                result.Add(info);
            }

            // An empty Frontier would be a navigation dead end: the standalone layout
            // pins focus to a rail that has nothing selectable on it. With no routes
            // at all, leave the list empty and let the "No route data" state show.
            if (result.Count == 0 && routes != null && routes.Count > 0)
            {
                var fallback = new ConstellationInfo
                {
                    Name = "Frontier",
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
                return RouteResult.NoRoute;
            if (start.isChallengeFile)
                return RouteResult.ChallengeFile;
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            if (Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.ShouldBlockRouteAttempt(route.RouteIndex))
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

            // Routing to the moon already in orbit is free; every other priced route
            // is charged here, exactly as vanilla charges its confirm node.
            int routeCost = Mathf.Max(0, route.Price);
            if (routeCost > 0 && terminal.groupCredits < routeCost)
                return RouteResult.NotEnoughCredits;

            ConstellationInfo constellation = FindConstellationForRoute(terminal, route);
            if (!ShipFuelAdapter.Reserve(route, constellation, out TerminalFuelQuote fuelQuote) || !fuelQuote.IsAffordable)
            {
                ShipFuelAdapter.RememberQuote(route, fuelQuote);
                return RouteResult.NotEnoughFuel;
            }

            LockContractForRoute(route, "terminal route selected");
            terminal.useCreditsCooldown = true;
            // Vanilla treats the second argument as the new group-credit total and
            // syncs it back to every client, so the charge rides along with the route.
            start.ChangeLevelServerRpc(route.RouteIndex, Mathf.Max(0, terminal.groupCredits - routeCost));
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
                    return Y4NGZCompany.ShipSystems.Takeover.FinaleRoutePolicy.GetRouteDenialText(route?.RouteIndex ?? -1);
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
            ResolveContractApi();
            return InvokeContractString(_contractTitleForLevelIdMethod, level, "NO CONTRACT");
        }

        internal static string GetContractTitle(MoonRouteInfo route)
        {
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
            ResolveContractApi();
            return InvokeContractString(
                _contractBriefingForLevelIdMethod,
                level,
                "No additional Company directive is attached to this moon.");
        }

        internal static string GetContractBriefing(MoonRouteInfo route)
        {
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
            ResolveContractApi();
            return InvokeContractString(_contractArtForLevelIdMethod, level, string.Empty);
        }

        internal static string GetContractArt(MoonRouteInfo route)
        {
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
                Type type = asm?.GetType("Y4NGZCompany.Contracts._Shared.MoonContractApi")
                            ?? asm?.GetType("LGUContractHUD.MoonContractApi");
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

        private static Assembly ResolveContractAssembly()
        {
            Assembly local = typeof(MoonDataProvider).Assembly;
            if (local.GetType("Y4NGZCompany.Contracts._Shared.MoonContractApi") != null)
                return local;

            Assembly y4ngz = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Y4NGZCompany");
            if (y4ngz?.GetType("Y4NGZCompany.Contracts._Shared.MoonContractApi") != null)
                return y4ngz;

            return AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "LGUContractHUD"
                    && a.GetType("LGUContractHUD.MoonContractApi") != null);
        }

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
