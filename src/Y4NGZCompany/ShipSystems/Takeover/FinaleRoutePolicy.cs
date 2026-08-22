using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine.SceneManagement;

#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
using Dawn;
#endif

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    /// <summary>
    /// Single source of truth for the finale moon's catalogue visibility and route access.
    /// The bundled Stadium stays hidden until the finale is armed; once armed, every
    /// participating catalogue is reduced to the configured finale target.
    /// </summary>
    internal static class FinaleRoutePolicy
    {
        internal const string EndgameConstellationName = "[ENDGAME]";
        internal const string StadiumSceneName = "Y4NGZEndgameStadium";

#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
        private static bool _dawnFilterRegistrationAttempted;
#endif

        private static bool _loggedMissingFinaleTarget;

        internal static bool IsFinaleActive
        {
            get
            {
                try
                {
                    if (TakeoverBootstrap.CfgFinalEndingEnabled?.Value != true)
                        return false;

                    if (TakeoverBootstrap.FinalEndingPending || EndingManager.RouteLocked || EndingManager.IsSaveArmed())
                        return true;

                    int completed = TimeOfDay.Instance != null
                        ? Math.Max(0, TimeOfDay.Instance.timesFulfilledQuota)
                        : 0;
                    int trigger = Math.Max(1, TakeoverBootstrap.CfgFinalEndingQuota?.Value ?? 10);
                    return completed >= trigger;
                }
                catch
                {
                    return false;
                }
            }
        }

        internal static int ResolveTargetLevelIndex()
        {
            SelectableLevel[] levels = StartOfRound.Instance?.levels;
            if (levels == null || levels.Length == 0)
                return -1;

            int configuredIndex = TakeoverBootstrap.CfgFinalMoonLevelIndex?.Value ?? -1;
            if (configuredIndex >= 0 && configuredIndex < levels.Length && levels[configuredIndex] != null)
                return configuredIndex;

            string configuredName = Normalize(TakeoverBootstrap.CfgFinalMoonName?.Value);
            if (!string.IsNullOrWhiteSpace(configuredName))
            {
                int exact = FindLevel(levels, level =>
                    Normalize(level.PlanetName) == configuredName
                    || Normalize(level.sceneName) == configuredName
                    || Normalize(level.name) == configuredName);
                if (exact >= 0)
                    return exact;

                int partial = FindLevel(levels, level =>
                    Normalize($"{level.PlanetName} {level.sceneName} {level.name}").Contains(configuredName));
                if (partial >= 0)
                    return partial;

                // An explicitly configured target is authoritative. Returning -1 lets
                // callers fail open instead of silently routing to a different moon.
                return -1;
            }

            // Empty legacy config falls back to the bundled, stable Stadium identity.
            return ResolveStadiumLevelIndex(levels);
        }

        /// <summary>
        /// #416 de-shipped the Y4NGZ Stadium map, so on a normal install no moon matches
        /// the finale target and the endgame simply does not exist. Nothing here loads a
        /// bundle - the map arrives (or does not) through DawnLib's own .duskmod scan and
        /// every lookup below is a name match over StartOfRound.levels - so absence needs
        /// no error handling, only a gate so the finale never arms against a moon that is
        /// not installed. Says so once per session, at info level, and stays quiet after.
        /// </summary>
        internal static bool IsFinaleTargetAvailable()
        {
            if (ResolveTargetLevelIndex() >= 0)
                return true;

            if (!_loggedMissingFinaleTarget)
            {
                _loggedMissingFinaleTarget = true;
                TakeoverBootstrap.Log?.LogInfo(
                    "[FinaleRoutePolicy] No finale moon is installed (the Y4NGZ Stadium map was retired in #416); the endgame sequence stays disabled.");
            }

            return false;
        }

        internal static int ResolveStadiumLevelIndex()
        {
            return ResolveStadiumLevelIndex(StartOfRound.Instance?.levels);
        }

        internal static bool IsStadiumLevel(SelectableLevel level)
        {
            return level != null
                && IsStadiumIdentity($"{level.PlanetName} {level.sceneName} {level.name}");
        }

        internal static bool IsStadiumScene(Scene scene)
        {
            return scene.IsValid()
                && scene.isLoaded
                && (string.Equals(scene.name, StadiumSceneName, StringComparison.OrdinalIgnoreCase)
                    || IsStadiumIdentity(scene.name));
        }

        internal static bool IsStadiumIdentity(string value)
        {
            string normalized = Normalize(value);
            return normalized.Contains("y4ngzendgamestadium")
                || normalized.Contains("y4ngzstadium");
        }

        internal static bool IsEndgameConstellation(string value)
        {
            return Normalize(value) == "endgame";
        }

        internal static bool IsStadiumRoute(int routeIndex, SelectableLevel level = null)
        {
            int stadium = ResolveStadiumLevelIndex();
            return (stadium >= 0 && routeIndex == stadium) || IsStadiumLevel(level);
        }

        internal static bool IsFinalTargetRoute(int routeIndex, SelectableLevel level = null)
        {
            int target = ResolveTargetLevelIndex();
            if (target >= 0)
                return routeIndex == target;

            return IsStadiumLevel(level);
        }

        internal static bool ShouldBlockRouteAttempt(int requestedLevelIndex)
        {
            if (EndingManager.IsAutoRouting)
                return false;

            if (IsFinaleActive)
            {
                int target = ResolveTargetLevelIndex();
                return target >= 0 && requestedLevelIndex != target;
            }

            int stadium = ResolveStadiumLevelIndex();
            return stadium >= 0 && requestedLevelIndex == stadium;
        }

        internal static string GetRouteDenialText(int requestedLevelIndex)
        {
            if (!IsFinaleActive && IsStadiumRoute(requestedLevelIndex))
                return "Y4NGZ Stadium is unavailable until the final quota is completed.";

            int target = ResolveTargetLevelIndex();
            return $"Route denied. The ship is locked to {GetLevelName(target)}.";
        }

        internal static IEnumerable<T> FilterCatalogue<T>(
            IEnumerable<T> source,
            Func<T, int> routeIndex,
            Func<T, SelectableLevel> level)
        {
            if (source == null)
                return Enumerable.Empty<T>();

            if (IsFinaleActive)
            {
                int target = ResolveTargetLevelIndex();
                // Fail open if the configured finale target is missing so a bad config cannot
                // erase the entire moon catalogue and trap the save.
                return target < 0
                    ? source
                    : source.Where(item => routeIndex(item) == target);
            }

            int stadium = ResolveStadiumLevelIndex();
            return source.Where(item =>
                !((stadium >= 0 && routeIndex(item) == stadium) || IsStadiumLevel(level(item))));
        }

        internal static void InitializeDawnFilter()
        {
#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
            if (_dawnFilterRegistrationAttempted)
                return;

            try
            {
                Type handler = typeof(LethalContent).Assembly.GetType("Dawn.MoonRegistrationHandler", throwOnError: false);
                FieldInfo algorithmField = handler?.GetField(
                    "MoonGroupAlgorithm",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                MainGroupAlgorithm algorithm = algorithmField?.GetValue(null) as MainGroupAlgorithm;
                if (algorithm == null)
                {
                    TakeoverBootstrap.Log?.LogWarning("[FinaleRoutePolicy] Dawn moon grouping algorithm was unavailable; vanilla catalogue filtering was not installed.");
                    return;
                }

                if (!algorithm.FilterSteps.Any(step => step is FinaleMoonFilterStep))
                    algorithm.FilterSteps.Add(new FinaleMoonFilterStep());
                _dawnFilterRegistrationAttempted = true;

                TakeoverBootstrap.Log?.LogInfo("[FinaleRoutePolicy] Installed Dawn catalogue finale filter.");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log?.LogWarning($"[FinaleRoutePolicy] Dawn catalogue filter registration failed: {ex.Message}");
            }
#endif
        }

        private static int ResolveStadiumLevelIndex(SelectableLevel[] levels)
        {
            return FindLevel(levels, IsStadiumLevel);
        }

        private static int FindLevel(SelectableLevel[] levels, Func<SelectableLevel, bool> predicate)
        {
            if (levels == null || predicate == null)
                return -1;

            for (int i = 0; i < levels.Length; i++)
            {
                SelectableLevel level = levels[i];
                if (level != null && predicate(level))
                    return i;
            }

            return -1;
        }

        private static string GetLevelName(int levelIndex)
        {
            SelectableLevel[] levels = StartOfRound.Instance?.levels;
            return levels != null && levelIndex >= 0 && levelIndex < levels.Length && levels[levelIndex] != null
                ? levels[levelIndex].PlanetName
                : "the final moon";
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return new string(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        }

#if Y4NGZCOMPANY_CUSTOMPASS_PUBLIC
        private sealed class FinaleMoonFilterStep : IMoonFilterStep
        {
            public IEnumerable<DawnMoonInfo> Filter(IEnumerable<DawnMoonInfo> input)
            {
                return FilterCatalogue(
                    input,
                    moon => Array.IndexOf(StartOfRound.Instance?.levels ?? Array.Empty<SelectableLevel>(), moon.Level),
                    moon => moon.Level);
            }
        }
#endif
    }
}
