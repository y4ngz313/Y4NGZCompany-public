using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class ShipFuelAdapter
    {
        private static bool _resolved;
        private static Type _apiType;
        private static Type _routeIndexCacheType;
        private static MethodInfo _getQuoteMethod;
        private static MethodInfo _reserveMethod;
        private static MethodInfo _setRouteIndexesMethod;
        private static MethodInfo _getFuelSourceFillCountMethod;
        private static MethodInfo _getFilledPumpFuelAmountMethod;
        private static MethodInfo _getConstellationEntryFuelCostMethod;
        private static MethodInfo _getMoonFuelCostForConstellationMethod;
        private static MethodInfo _isFuelSystemEnabledMethod;
        private static bool _loggedResolveResult;
        private static bool _loggedUnavailableQuote;
        private static readonly Dictionary<int, TerminalFuelQuote> LastQuotesByRouteIndex = new Dictionary<int, TerminalFuelQuote>();

        internal static TerminalFuelQuote GetQuote(MoonRouteInfo route, ConstellationInfo constellation)
        {
            Resolve();
            if (_getQuoteMethod == null)
            {
                LogUnavailableQuote("fuel quote method unavailable");
                return UnavailableQuote();
            }

            try
            {
                TerminalFuelQuote quote = ConvertQuote(_getQuoteMethod.Invoke(null, BuildArgs(route, constellation)));
                if (!quote.FuelSystemAvailable && IsFuelSystemEnabled())
                    LogUnavailableQuote("ship systems API returned unavailable quote");
                RememberQuote(route, quote);
                return quote;
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Fuel] Fuel quote failed: {e.Message}");
                return UnavailableQuote();
            }
        }

        internal static bool Reserve(MoonRouteInfo route, ConstellationInfo constellation, out TerminalFuelQuote quote)
        {
            Resolve();
            quote = GetQuote(route, constellation);
            if (_reserveMethod == null)
                return true;

            try
            {
                object[] args = BuildReserveArgs(route, constellation);
                bool reserved = _reserveMethod.Invoke(null, args) is bool result && result;
                quote = ExtractReserveQuote(args) ?? quote;
                RememberQuote(route, quote);
                return reserved;
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Fuel] Fuel reservation failed: {e.Message}");
                return true;
            }
        }

        internal static void NoteConstellationRoutes(ConstellationInfo constellation)
        {
            Resolve();
            if (_setRouteIndexesMethod == null || constellation == null)
                return;

            try
            {
                int[] routeIndexes = constellation.Routes?
                    .Where(route => route != null && route.RouteIndex >= 0)
                    .Select(route => route.RouteIndex)
                    .Distinct()
                    .OrderBy(index => index)
                    .ToArray() ?? Array.Empty<int>();

                _setRouteIndexesMethod.Invoke(null, new object[] { constellation.Key, routeIndexes });
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Fuel] Fuel route cache update failed: {e.Message}");
            }
        }

        internal static void RememberQuote(MoonRouteInfo route, TerminalFuelQuote quote)
        {
            if (route == null || quote == null)
                return;

            LastQuotesByRouteIndex[route.RouteIndex] = quote;
        }

        internal static TerminalFuelQuote GetLastQuote(MoonRouteInfo route)
        {
            if (route == null)
                return UnavailableQuote();

            return LastQuotesByRouteIndex.TryGetValue(route.RouteIndex, out TerminalFuelQuote quote)
                ? quote
                : UnavailableQuote();
        }

        // "Disabled" and "unavailable" both produce an unavailable quote, but the
        // terminal renders nothing for the first and a diagnostic line for the second.
        internal static bool IsFuelSystemEnabled()
        {
            Resolve();
            if (_isFuelSystemEnabledMethod == null)
                return true;

            try
            {
                return !(_isFuelSystemEnabledMethod.Invoke(null, null) is bool enabled) || enabled;
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Fuel] Fuel system enabled probe failed: {e.Message}");
                return true;
            }
        }

        internal static int GetFuelSourceFillCount()
        {
            Resolve();
            return InvokeInt(_getFuelSourceFillCountMethod, 3);
        }

        internal static int GetFilledPumpFuelAmount()
        {
            Resolve();
            return InvokeInt(_getFilledPumpFuelAmountMethod, 30);
        }

        internal static float GetConstellationEntryFuelCost(ConstellationInfo constellation)
        {
            Resolve();
            return InvokeFloat(
                _getConstellationEntryFuelCostMethod,
                new object[] { constellation?.Name ?? string.Empty },
                14f);
        }

        internal static float GetMoonFuelCostForConstellation(ConstellationInfo constellation)
        {
            float fallback = (float)Math.Ceiling(GetConstellationEntryFuelCost(constellation) * 0.25f);
            Resolve();
            return InvokeFloat(
                _getMoonFuelCostForConstellationMethod,
                new object[] { constellation?.Name ?? string.Empty, false },
                fallback);
        }

        private static object[] BuildArgs(MoonRouteInfo route, ConstellationInfo constellation)
        {
            return new object[]
            {
                route?.RouteIndex ?? -1,
                route?.Level?.levelID ?? -1,
                route?.DisplayName ?? string.Empty,
                MoonDataProvider.FormatRisk(route?.Level),
                constellation?.Key ?? string.Empty,
                constellation?.Name ?? string.Empty,
                MoonDataProvider.IsCompanyMoon(route?.Level),
            };
        }

        private static object[] BuildReserveArgs(MoonRouteInfo route, ConstellationInfo constellation)
        {
            object[] input = BuildArgs(route, constellation);
            return new[]
            {
                input[0], input[1], input[2], input[3], input[4], input[5], input[6], null,
            };
        }

        private static TerminalFuelQuote ExtractReserveQuote(object[] args)
        {
            if (args == null || args.Length == 0)
                return null;

            object quote = args[args.Length - 1];
            return quote != null ? ConvertQuote(quote) : null;
        }

        private static TerminalFuelQuote ConvertQuote(object quote)
        {
            TerminalFuelQuote result = UnavailableQuote();
            if (quote == null)
                return result;

            Type type = quote.GetType();
            result.FuelSystemAvailable = GetBool(type, quote, "FuelSystemAvailable", true);
            result.IsAffordable = GetBool(type, quote, "IsAffordable", true);
            result.IsCurrentConstellation = GetBool(type, quote, "IsCurrentConstellation", false);
            result.HasFuelSource = GetBool(type, quote, "HasFuelSource", false);
            result.FuelAvailable = GetFloat(type, quote, "FuelAvailable", 100f);
            result.FuelCapacity = GetFloat(type, quote, "FuelCapacity", 100f);
            result.ReservedFuel = GetFloat(type, quote, "ReservedFuel", 0f);
            result.EntryFuelCost = GetFloat(type, quote, "EntryFuelCost", 0f);
            result.MoonFuelCost = GetFloat(type, quote, "MoonFuelCost", 0f);
            result.TotalFuelCost = GetFloat(type, quote, "TotalFuelCost", result.EntryFuelCost + result.MoonFuelCost);
            result.FuelAfterRoute = GetFloat(type, quote, "FuelAfterRoute", result.FuelAvailable - result.TotalFuelCost);
            result.ConstellationName = GetString(type, quote, "ConstellationName", string.Empty);
            result.DenialText = GetString(type, quote, "DenialText", string.Empty);
            return result;
        }

        private static void Resolve()
        {
            if (_resolved)
                return;
            _resolved = true;

            try
            {
                _apiType = FindType("Y4NGZCompany.ShipSystems.Layout.ShipSystemsApi", "GetFuelQuoteForRoute", "TryReserveFuelForRoute");
                _routeIndexCacheType = FindType("Y4NGZCompany.ShipSystems.Fuel.FuelRouteConstellationIndexCache");

                BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                _getQuoteMethod = GetMethod("GetRouteFuelQuote", flags) ?? GetMethod("GetFuelQuoteForRoute", flags);
                _reserveMethod = GetMethod("ReserveRouteFuel", flags) ?? GetMethod("TryReserveFuelForRoute", flags);
                _getFuelSourceFillCountMethod = GetMethod("GetFuelSourceFillCount", flags);
                _getFilledPumpFuelAmountMethod = GetMethod("GetFilledPumpFuelAmount", flags);
                _getConstellationEntryFuelCostMethod = GetMethod("GetConstellationEntryFuelCost", flags);
                _getMoonFuelCostForConstellationMethod = GetMethod("GetMoonFuelCostForConstellation", flags);
                _isFuelSystemEnabledMethod = GetMethod("IsFuelSystemEnabled", flags);
                _setRouteIndexesMethod = _routeIndexCacheType?.GetMethod("SetRouteIndexes", flags);
                LogResolveResult();
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Fuel] Reflection resolve failed: {e.Message}");
            }
        }

        private static void LogResolveResult()
        {
            if (_loggedResolveResult)
                return;
            _loggedResolveResult = true;

            TerminalBootstrap.Log?.LogInfo(
                "[Fuel] Terminal bridge resolved: api="
                + (_apiType != null ? _apiType.Assembly.GetName().Name : "none")
                + ", quote=" + (_getQuoteMethod != null ? _getQuoteMethod.Name : "none")
                + ", reserve=" + (_reserveMethod != null ? _reserveMethod.Name : "none")
                + ", routeCache=" + (_routeIndexCacheType != null ? _routeIndexCacheType.Assembly.GetName().Name : "none"));
        }

        private static void LogUnavailableQuote(string reason)
        {
            if (_loggedUnavailableQuote)
                return;
            _loggedUnavailableQuote = true;
            TerminalBootstrap.Log?.LogWarning("[Fuel] Terminal fuel quote unavailable: " + reason + ".");
        }

        private static Type FindType(string fullName, params string[] requiredMethods)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            // #611 task 1.3: the hard-coded ", Y4NGZCompany" probe is gone. Both types this
            // resolves live in the same future assembly as this adapter, and an unqualified
            // Type.GetType searches exactly that assembly (plus the BCL) — so this finds them
            // whatever the assembly ends up being called, which the literal could not. The
            // legacy standalone name and the AppDomain scan below stay: they are what finds a
            // separately shipped Ship Systems build.
            Type preferred = Type.GetType(fullName, throwOnError: false)
                ?? Type.GetType(fullName + ", LGUShipSystems", throwOnError: false);
            if (HasRequiredMethods(preferred, requiredMethods))
                return preferred;

            Type fallback = preferred;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type candidate = SafeGetType(assembly, fullName);
                if (candidate == null)
                    continue;

                if (fallback == null)
                    fallback = candidate;
                if (HasRequiredMethods(candidate, requiredMethods, flags))
                    return candidate;
            }

            return fallback;
        }

        private static bool HasRequiredMethods(Type type, string[] requiredMethods)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            return HasRequiredMethods(type, requiredMethods, flags);
        }

        private static bool HasRequiredMethods(Type type, string[] requiredMethods, BindingFlags flags)
        {
            if (type == null)
                return false;
            if (requiredMethods == null || requiredMethods.Length == 0)
                return true;

            return requiredMethods.All(name => type.GetMethod(name, flags) != null);
        }

        private static Type SafeGetType(Assembly assembly, string fullName)
        {
            try
            {
                return assembly?.GetType(fullName, throwOnError: false);
            }
            catch
            {
                return null;
            }
        }

        private static MethodInfo GetMethod(string name, BindingFlags flags)
        {
            return _apiType?.GetMethod(name, flags);
        }

        private static TerminalFuelQuote UnavailableQuote()
        {
            return new TerminalFuelQuote { FuelSystemAvailable = false };
        }

        private static bool GetBool(Type type, object instance, string name, bool fallback)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (field != null && field.GetValue(instance) is bool fieldValue)
                return fieldValue;

            PropertyInfo property = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return property != null && property.GetValue(instance) is bool propertyValue ? propertyValue : fallback;
        }

        private static float GetFloat(Type type, object instance, string name, float fallback)
        {
            object value = GetMemberValue(type, instance, name);
            if (value is float f)
                return f;
            if (value is double d)
                return (float)d;
            if (value is int i)
                return i;
            return fallback;
        }

        private static string GetString(Type type, object instance, string name, string fallback)
        {
            return GetMemberValue(type, instance, name) as string ?? fallback;
        }

        private static object GetMemberValue(Type type, object instance, string name)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (field != null)
                return field.GetValue(instance);

            return type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(instance);
        }

        private static int InvokeInt(MethodInfo method, int fallback)
        {
            try
            {
                object value = method?.Invoke(null, Array.Empty<object>());
                if (value is int i)
                    return i;
                if (value is float f)
                    return (int)Math.Round(f);
                return fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private static float InvokeFloat(MethodInfo method, object[] args, float fallback)
        {
            try
            {
                object value = method?.Invoke(null, args ?? Array.Empty<object>());
                if (value is float f)
                    return f;
                if (value is double d)
                    return (float)d;
                if (value is int i)
                    return i;
                return fallback;
            }
            catch
            {
                return fallback;
            }
        }
    }
}
